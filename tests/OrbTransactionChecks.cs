using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

// Tests managed persistence/packet contracts in the built DLL with original game types.
// Run under the original game's Mono: desktop .NET Framework cannot load every game
// type used by ZPackage. No Unity scene, RPC transport, player save, or server starts.
internal static class OrbTransactionChecks
{
    private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private const BindingFlags AnyStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private const string TransactionId = "00112233445566778899aabbccddeeff";
    private const string OrbId = "ffeeddccbbaa99887766554433221100";
    private static int passed;
    private static Type pendingType;
    private static Type snapshotType;
    private static Type journalType;
    private static Type entryType;
    private static Type orbSystemType;
    private static Type preparedType;
    private static Type releaseRequestType;
    private static Type releaseResultType;
    private static Type packageType;
    private static Type zdoIdType;

    private static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Usage: OrbTransactionChecks.exe <built FeedLikeGrandma.dll>");
            return 2;
        }

        string pluginPath = Path.GetFullPath(args[0]);
        AppDomain.CurrentDomain.AssemblyResolve += (_, eventArgs) =>
        {
            string path = Path.Combine(Path.GetDirectoryName(pluginPath), new AssemblyName(eventArgs.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };

        try
        {
            Assembly plugin = Assembly.LoadFrom(pluginPath);
            orbSystemType = plugin.GetType("FeedLikeGrandma.TamingOrbSystem", true);
            pendingType = plugin.GetType("FeedLikeGrandma.TamingOrbSystem+OrbPendingItemState", true);
            snapshotType = plugin.GetType("FeedLikeGrandma.TamingOrbSystem+OrbItemSnapshot", true);
            journalType = plugin.GetType("FeedLikeGrandma.TamingOrbJournal", true);
            entryType = journalType.GetNestedType("Entry", BindingFlags.NonPublic);
            CheckPendingPersistence();
            CheckJournal();
            preparedType = orbSystemType.GetNestedType("OrbCapturePrepared", BindingFlags.NonPublic);
            releaseRequestType = orbSystemType.GetNestedType("OrbReleaseRequest", BindingFlags.NonPublic);
            releaseResultType = orbSystemType.GetNestedType("OrbReleaseResult", BindingFlags.NonPublic);
            packageType = preparedType.GetMethod("Write", AnyInstance).ReturnType;
            zdoIdType = preparedType.GetProperty("TargetId", AnyInstance).PropertyType;
            CheckEmptyOrbProtocol();
            CheckCompletedReleaseProof();
            CheckSharedCooldown();
            CheckEffectReplay(plugin);
            string runtime = Type.GetType("Mono.Runtime") == null ? ".NET Framework" : "Mono";
            Console.WriteLine("Passed " + passed + " Orb checks (" + runtime + " " + Environment.Version + ").");
            Console.WriteLine("Scope: managed persistence, packets, receipts, shared cooldown and effect replay. No Unity, transport or multiplayer execution.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static void CheckSharedCooldown()
    {
        var gate = Activator.CreateInstance(orbSystemType.GetNestedType("OrbUseGate", BindingFlags.NonPublic), true);
        bool Allow(long peer, string tx, double time) =>
            (bool)Invoke(gate, "AllowRequest", peer, tx, time);

        Require(Allow(10, "capture", 1), "first action has no cooldown");
        Invoke(gate, "Reserve", 10L, "capture", 1d);
        Require(!Allow(10, "other-orb", 1.01), "second Orb cannot race an active reservation");
        Require(Allow(11, "other-player", 1.01), "another player can use an Orb independently");
        Invoke(gate, "Cancel", 10L, "capture");
        Require(!Allow(10, "other-orb", 1.02), "refused concurrent request stays refused after cancellation");
        Require(Allow(10, "failed-retry", 1.02), "cancelled preparation leaves no cooldown");
        Invoke(gate, "Reserve", 10L, "failed-retry", 1.02);
        Invoke(gate, "Cancel", 10L, "capture");
        Require(!Allow(10, "late", 1.03), "old cancellation cannot unlock a newer action");
        Invoke(gate, "Cancel", 10L, "failed-retry");
        Invoke(gate, "Succeed", 10L, 2d);
        Require(!Allow(10, "immediate", 2), "success blocks a new request in the same frame");
        Require(Allow(11, "independent", 2.1), "one player's success does not delay another player");
        Invoke(gate, "Succeed", 10L, 1.5d);
        Require(!Allow(10, "release", 2.999), "a late older success cannot shorten the one-second cooldown");
        Require(Allow(10, "fresh", 3), "a new action is allowed exactly one second after success");
        Require(!Allow(10, "release", 3.05), "delayed copy of refused action cannot reserve an abandoned Orb");
        Invoke(gate, "Reserve", 10L, "lost", 6d);
        Require(!Allow(10, "still-pending", 35.99), "a pending request keeps its separate timeout");
        Require(Allow(10, "replacement", 36), "lost response cannot permanently block unrelated Orbs");
        Invoke(gate, "Succeed", 10L, 37d);
        Invoke(gate, "Reject", 11L, "too-far", 37d);
        Require(!Allow(11, "spam", 37.24), "a server refusal briefly limits new actions");
        Require(Allow(12, "unaffected", 37.24), "another player's failure cannot delay a new user");
        Require(Allow(11, "retry", 37.25), "repeated input does not extend the quarter-second retry delay");
        Require(!Allow(11, "too-far", 37.26), "a delayed copy of the failed validation cannot start an action");
        Require(!Allow(11, "spam", 37.27), "a rate-limited packet cannot start an action on replay");
        Invoke(gate, "Reserve", 11L, "retry", 37.28);
        Invoke(gate, "Cancel", 11L, "retry");
        Invoke(gate, "Fail", 11L, 37.3);
        Require(!Allow(11, "retry-too-soon", 37.4), "post-reservation failure also blocks rapid attempts");
        Require(Allow(11, "fresh-attempt", 37.6), "a failure does not start the success cooldown");
        Invoke(gate, "Fail", 11L, 37.7);
        Invoke(gate, "Clear");
        Require(Allow(11, "spam", 37.71), "session reset clears the retry delay and blocked attempts");
        Require(Allow(10, "release", 37.71), "session reset clears both cooldown and prior refusals");
    }

    private static void CheckEffectReplay(Assembly plugin)
    {
        var accept = plugin.GetType("FeedLikeGrandma.TamingOrbEffects", true).GetMethod("Accept", AnyStatic);
        long now = TimeSpan.TicksPerMinute;
        Guid first = Guid.NewGuid();
        bool Play(Guid id, long sent) => (bool)accept.Invoke(null, new object[] { id, sent, now });
        Require(Play(first, now), "new confirmed effect accepted");
        Require(Play(Guid.NewGuid(), now), "two players can have effects in the same tick");
        Require(!Play(first, now), "duplicate effect ignored even after another player's effect");
        Require(!Play(Guid.NewGuid(), now - 6 * TimeSpan.TicksPerSecond), "expired effect ignored");
        Require(!Play(Guid.NewGuid(), now + 6 * TimeSpan.TicksPerSecond), "future effect ignored");
    }

    private static void CheckEmptyOrbProtocol()
    {
        object ordinary = NewPrepared();
        object legacyPackage = Activator.CreateInstance(packageType);
        foreach (object field in new object[] { TransactionId, false, false, Get(ordinary, "TargetId"), "Lox", "", "", "blocked" })
            WritePackageField(legacyPackage, field);
        byte[] legacy = PackageBytes(legacyPackage);
        Require(PackageBytes(Invoke(ordinary, "Write")).SequenceEqual(legacy),
            "ordinary prepared reply retains exact legacy bytes without an optional false trailer");

        object parsed;
        Require(TryReadPacket(preparedType, legacy, out parsed) && !(bool)Get(parsed, "RecoverEmptyOrb"),
            "legacy server reply defaults to no empty-orb recovery authorization");
        Require(PackageBytes(Invoke(parsed, "Write")).SequenceEqual(legacy),
            "legacy prepared bytes remain identical after parse/write for immutable journal recovery");

        object captured = NewPrepared();
        Set(captured, "Success", true);
        Set(captured, "Payload", "captured/payload=+/한글");
        Set(captured, "CreatureManagerState", "{\"modifier\":\"Armored\"}");
        object capturedLegacyPackage = Activator.CreateInstance(packageType);
        foreach (object field in new object[] { TransactionId, true, false, Get(captured, "TargetId"), "Lox",
            Get(captured, "Payload"), Get(captured, "CreatureManagerState"), "blocked" })
            WritePackageField(capturedLegacyPackage, field);
        byte[] capturedLegacy = PackageBytes(capturedLegacyPackage);
        Require(PackageBytes(Invoke(captured, "Write")).SequenceEqual(capturedLegacy) &&
                TryReadPacket(preparedType, capturedLegacy, out parsed) &&
                PackageBytes(Invoke(parsed, "Write")).SequenceEqual(capturedLegacy),
            "successful prepared payload and modifier bytes remain unchanged when old journal data is reserialized");

        Set(ordinary, "RecoverEmptyOrb", true);
        byte[] recovery = PackageBytes(Invoke(ordinary, "Write"));
        Require(recovery.SequenceEqual(legacy.Concat(new byte[] { 1 })),
            "server recovery authorization adds only its optional true trailer");
        Require(TryReadPacket(preparedType, recovery, out parsed) && (bool)Get(parsed, "RecoverEmptyOrb") &&
                !(bool)Get(parsed, "Success") && !(bool)Get(parsed, "RetryOwner"),
            "recovery authorization round trips only as a failed, non-retrying capture reply");

        object oldReader = NewPackage(recovery);
        Require((string)Invoke(oldReader, "ReadString") == TransactionId &&
                !(bool)Invoke(oldReader, "ReadBool") && !(bool)Invoke(oldReader, "ReadBool"),
            "legacy reader still sees a failed capture at the start of an extended reply");
        Require(Invoke(oldReader, "ReadZDOID").Equals(Get(ordinary, "TargetId")) &&
                (string)Invoke(oldReader, "ReadString") == "Lox" &&
                (string)Invoke(oldReader, "ReadString") == "" &&
                (string)Invoke(oldReader, "ReadString") == "" &&
                (string)Invoke(oldReader, "ReadString") == "blocked",
            "legacy reader consumes unchanged fields and ignores the recovery trailer");

        foreach (byte[] invalid in new[]
        {
            legacy.Take(legacy.Length - 1).ToArray(),
            legacy.Concat(new byte[] { 0 }).ToArray(),
            legacy.Concat(new byte[] { 2 }).ToArray(),
            recovery.Concat(new byte[] { 1 }).ToArray()
        })
            Require(!TryReadPacket(preparedType, invalid, out parsed), "reject truncated or malformed recovery reply");

        foreach (string conflicting in new[] { "Success", "RetryOwner" })
        {
            object conflict = NewPrepared();
            Set(conflict, "RecoverEmptyOrb", true);
            Set(conflict, conflicting, true);
            Require(!TryReadPacket(preparedType, PackageBytes(Invoke(conflict, "Write")), out parsed),
                "recovery authorization cannot also signal " + conflicting);
        }
        foreach (string content in new[] { "Payload", "CreatureManagerState" })
        {
            object conflict = NewPrepared();
            Set(conflict, "RecoverEmptyOrb", true);
            Set(conflict, content, "unexpected-content");
            Require(!TryReadPacket(preparedType, PackageBytes(Invoke(conflict, "Write")), out parsed),
                "empty-orb recovery reply cannot carry " + content);
        }
    }

    private static void CheckCompletedReleaseProof()
    {
        object valid = NewCompletedReleaseEntry();
        Require(IsCompletedReleaseProof(valid, OrbId), "matching successful release receipt authorizes retiring an empty identity");
        Require(!IsCompletedReleaseProof(valid, Guid.NewGuid().ToString("N")), "release receipt cannot authorize another orb identity");

        foreach (Action<object> change in new Action<object>[]
        {
            entry => Set(entry, "Kind", "capture"),
            entry => Set(entry, "State", "Reserved"),
            entry => Set(entry, "State", "Committing"),
            entry => Set(entry, "State", "CompletedFailure"),
            entry => Set(entry, "OrbId", Guid.NewGuid().ToString("N")),
            entry => Set(entry, "TransactionId", Guid.NewGuid().ToString("N")),
            entry => Set(entry, "RequestData", "invalid-base64!"),
            entry => Set(entry, "ResultData", "invalid-base64!"),
            entry => Set(entry, "ResultData", "")
        })
        {
            object invalid = NewCompletedReleaseEntry();
            change(invalid);
            Require(!IsCompletedReleaseProof(invalid, OrbId), "incomplete, unrelated, or corrupt receipt cannot authorize empty-orb recovery");
        }

        foreach (string property in new[] { "TransactionId", "OrbId" })
        {
            object request = NewReleaseRequest();
            Set(request, property, Guid.NewGuid().ToString("N"));
            object entry = NewCompletedReleaseEntry();
            Set(entry, "RequestData", PacketText(request));
            Require(!IsCompletedReleaseProof(entry, OrbId), "release request must match receipt " + property);

            object result = NewReleaseResult();
            Set(result, property, Guid.NewGuid().ToString("N"));
            entry = NewCompletedReleaseEntry();
            Set(entry, "ResultData", PacketText(result));
            Require(!IsCompletedReleaseProof(entry, OrbId), "release result must match receipt " + property);
        }

        object failed = NewReleaseResult();
        Set(failed, "Success", false);
        object failedEntry = NewCompletedReleaseEntry();
        Set(failedEntry, "ResultData", PacketText(failed));
        Require(!IsCompletedReleaseProof(failedEntry, OrbId), "receipt label alone is insufficient without successful release result");

        object noCreature = NewReleaseResult();
        Set(noCreature, "SpawnedId", Activator.CreateInstance(zdoIdType));
        object noCreatureEntry = NewCompletedReleaseEntry();
        Set(noCreatureEntry, "ResultData", PacketText(noCreature));
        Require(!IsCompletedReleaseProof(noCreatureEntry, OrbId), "successful release result must identify its spawned creature");

        object otherHolder = NewReleaseRequest();
        Set(otherHolder, "RequesterId", NewZdoId(987654321L, 567U));
        object transferred = NewCompletedReleaseEntry();
        Set(transferred, "RequestData", PacketText(otherHolder));
        Require(IsCompletedReleaseProof(transferred, OrbId), "retiring empty identity does not bind it to an obsolete holder ZDOID");

        string directory = Path.Combine(Path.GetTempPath(), "FeedLikeGrandma-OrbProofTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const long world = 31415926L;
            object journal = OpenJournal(directory, world);
            try
            {
                string error;
                Require(SaveJournal(journal, valid, out error), "persist completed release proof fixture");
                byte[] before = ReadOpenJournal(JournalPath(directory, world));
                object stored;
                Require(GetReceipt(journal, TransactionId, out stored) && IsCompletedReleaseProof(stored, OrbId),
                    "persisted release proof remains eligible without world or Unity state");
                Require(ReadOpenJournal(JournalPath(directory, world)).SequenceEqual(before) &&
                        IsBlocked(journal, OrbId, "capture") && IsBlocked(journal, OrbId, "release"),
                    "empty-identity proof preserves exact journal bytes and old identity replay protection");
            }
            finally { ((IDisposable)journal).Dispose(); }
        }
        finally
        {
            // Only this runner's newly-created exact temporary directory is removed.
            Directory.Delete(directory, true);
        }
    }

    private static object NewPrepared()
    {
        object value = Activator.CreateInstance(preparedType, true);
        Set(value, "TransactionId", TransactionId);
        Set(value, "TargetId", NewZdoId(42L, 24U));
        Set(value, "ExpectedPrefab", "Lox");
        Set(value, "Message", "blocked");
        return value;
    }

    private static object NewReleaseRequest()
    {
        object value = Activator.CreateInstance(releaseRequestType, true);
        Set(value, "TransactionId", TransactionId);
        Set(value, "OrbId", OrbId);
        Set(value, "RequesterId", NewZdoId(42L, 1U));
        Set(value, "Payload", "opaque-existing-release-payload");
        return value;
    }

    private static object NewReleaseResult()
    {
        object value = Activator.CreateInstance(releaseResultType, true);
        Set(value, "TransactionId", TransactionId);
        Set(value, "OrbId", OrbId);
        Set(value, "Success", true);
        Set(value, "SpawnedId", NewZdoId(42L, 2U));
        return value;
    }

    private static object NewCompletedReleaseEntry()
    {
        object entry = NewEntry(TransactionId, OrbId, "release", "CompletedSuccess");
        Set(entry, "RequestData", PacketText(NewReleaseRequest()));
        Set(entry, "ResultData", PacketText(NewReleaseResult()));
        return entry;
    }

    private static bool IsCompletedReleaseProof(object entry, string orbId)
    {
        MethodInfo proof = releaseResultType.GetMethod("IsCompletedReleaseForEmptyOrb", AnyStatic);
        if (proof == null) throw new MissingMethodException("IsCompletedReleaseForEmptyOrb");
        return (bool)proof.Invoke(null, new[] { entry, orbId });
    }

    private static object NewZdoId(long userId, uint objectId) => Activator.CreateInstance(zdoIdType, userId, objectId);
    private static object NewPackage(byte[] bytes) => Activator.CreateInstance(packageType, new object[] { Convert.ToBase64String(bytes) });
    private static byte[] PackageBytes(object package) => Convert.FromBase64String((string)Invoke(package, "GetBase64"));
    private static string PacketText(object packet) => (string)Invoke(Invoke(packet, "Write"), "GetBase64");

    private static byte[] ReadOpenJournal(string path)
    {
        // Share the existing writer while requesting only read access; production
        // journal sharing/locking remains unchanged.
        using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (MemoryStream output = new MemoryStream())
        {
            input.CopyTo(output);
            return output.ToArray();
        }
    }

    private static void WritePackageField(object package, object field)
    {
        packageType.GetMethod("Write", AnyInstance, null, new[] { field.GetType() }, null).Invoke(package, new[] { field });
    }

    private static bool TryReadPacket(Type type, byte[] bytes, out object message)
    {
        object[] arguments = { NewPackage(bytes), null };
        bool result = (bool)type.GetMethod("TryRead", AnyStatic).Invoke(null, arguments);
        message = arguments[1];
        return result;
    }

    private static void CheckPendingPersistence()
    {
        foreach (int action in new[] { 1, 2 })
        {
            foreach (int phase in new[] { 1, action == 1 ? 2 : 3 })
            {
                object state = NewPending(action, phase);
                string encoded;
                Require(SerializePending(state, out encoded), "serialize pending action/phase " + action + "/" + phase);
                object restored;
                Require(DeserializePending(encoded, out restored), "reload pending action/phase " + action + "/" + phase);
                Require((bool)Invoke(state, "MatchesIdentity", restored), "retain pending transaction/world/orb identity");
                Require((bool)Invoke(Get(state, "Previous"), "Matches", Get(restored, "Previous")), "retain rollback payload/CM state/stack/variant");
                Require((string)Get(restored, "RequestData") == "opaque/request=+/한글" &&
                        (string)Get(restored, "PreparedData") == (action == 1 ? "prepared/payload=+/" : "") &&
                        (string)Get(restored, "SpawnedId") == (action == 2 && phase == 3 ? "-1234567890123456789:4294967295" : ""),
                        "retain request/prepared/spawn recovery data");
                string roundTrip;
                Require(SerializePending(restored, out roundTrip) && roundTrip == encoded, "stable pending serialized bytes");
            }
        }

        string valid;
        Require(SerializePending(NewPending(2, 3), out valid), "prepare pending release fixture");
        byte[] bytes = Convert.FromBase64String(valid);
        foreach (string invalid in new[] { "", "not-base64!", Convert.ToBase64String(bytes.Take(bytes.Length - 1).ToArray()),
            Convert.ToBase64String(bytes.Concat(new byte[] { 0 }).ToArray()) })
        {
            object rejected;
            Require(!DeserializePending(invalid, out rejected) && rejected == null, "reject damaged/truncated/trailing pending state");
        }
        bytes[0] = 2;
        object parsed;
        Require(!DeserializePending(Convert.ToBase64String(bytes), out parsed) && parsed == null, "reject unsupported pending version");

        foreach (Action<object> invalidate in new Action<object>[]
        {
            state => Set(state, "WorldUid", 0L),
            state => Set(state, "TransactionId", "not-a-transaction"),
            state => Set(state, "OrbId", "not-an-orb"),
            state => SetEnum(state, "Action", 3),
            state => SetEnum(state, "Phase", 2),
            state => Set(state, "SpawnedId", "0:0"),
            state => Set(state, "SpawnedId", "1:4294967296"),
            state => Set(state, "SpawnedId", "1:2:3"),
            state => Set(state, "PreparedData", "capture-data-on-release"),
            state => Set(Get(state, "Previous"), "Stack", 0),
            state => Set(Get(state, "Previous"), "Variant", -1),
            state => Set(Get(state, "Previous"), "HadPayload", false)
        })
        {
            object invalid = NewPending(2, 3);
            invalidate(invalid);
            string ignored;
            Require(!SerializePending(invalid, out ignored) && ignored == "", "reject invalid pending contract before persistence");
        }

        object capture = NewPending(1, 2);
        SetEnum(capture, "Phase", 3);
        string output;
        Require(!SerializePending(capture, out output), "capture cannot enter release spawning phase");
        capture = NewPending(1, 2);
        Set(capture, "SpawnedId", "1:2");
        Require(!SerializePending(capture, out output), "capture cannot carry released creature ID");

        object identity = NewPending(2, 1);
        object other = NewPending(2, 1);
        Set(other, "WorldUid", 1122334456L);
        Require(!(bool)Invoke(identity, "MatchesIdentity", other), "pending identity isolates worlds");
        other = NewPending(1, 1);
        Require(!(bool)Invoke(identity, "MatchesIdentity", other), "pending identity isolates action kind");
        other = NewPending(2, 1);
        Set(other, "TransactionId", Guid.NewGuid().ToString("N"));
        Require(!(bool)Invoke(identity, "MatchesIdentity", other), "pending identity isolates transaction generations");
        other = NewPending(2, 1);
        Set(other, "OrbId", Guid.NewGuid().ToString("N"));
        Require(!(bool)Invoke(identity, "MatchesIdentity", other), "pending identity isolates orbs");
    }

    private static object NewPending(int action, int phase)
    {
        object snapshot = Activator.CreateInstance(snapshotType, true);
        Set(snapshot, "HadPayload", true);
        Set(snapshot, "Payload", "original/creature=+/한글");
        Set(snapshot, "HadCreatureManagerState", true);
        Set(snapshot, "CreatureManagerState", "{\"modifier\":\"Armored\"}");
        Set(snapshot, "Variant", 1);
        Set(snapshot, "Stack", 1);
        object state = Activator.CreateInstance(pendingType, true);
        Set(state, "TransactionId", TransactionId);
        Set(state, "OrbId", OrbId);
        Set(state, "WorldUid", 1122334455L);
        SetEnum(state, "Action", action);
        SetEnum(state, "Phase", phase);
        Set(state, "SpawnedId", action == 2 && phase == 3 ? "-1234567890123456789:4294967295" : "");
        Set(state, "RequestData", "opaque/request=+/한글");
        Set(state, "PreparedData", action == 1 ? "prepared/payload=+/" : "");
        Set(state, "Previous", snapshot);
        return state;
    }

    private static void CheckJournal()
    {
        string directory = Path.Combine(Path.GetTempPath(), "FeedLikeGrandma-OrbTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            CheckJournalStateMachine(directory);
            CheckJournalDamagedFiles(directory);
            CheckJournalWriteFailure(directory);
        }
        finally
        {
            // The only recursive removal is this runner's freshly-created, exact temp directory.
            Directory.Delete(directory, true);
        }
    }

    private static void CheckJournalStateMachine(string directory)
    {
        const long world = 1234567L;
        string path = JournalPath(directory, world);
        object journal = OpenJournal(directory, world);
        string captureId = Guid.NewGuid().ToString("N");
        string releaseId = Guid.NewGuid().ToString("N");
        try
        {
            Require((long)Get(journal, "WorldUid") == world && (bool)Get(journal, "IsHealthy"), "open healthy world-specific journal");
            object second;
            string error;
            Require(!TryOpenJournal(directory, world, out second, out error) && second == null && error.Length != 0,
                    "second writer cannot open an active world journal");

            object capture = NewEntry(captureId, OrbId, "capture", "Reserved");
            Require(SaveJournal(journal, capture, out error), "persist capture reservation before destruction");
            Require(IsBlocked(journal, OrbId, "capture") && IsBlocked(journal, OrbId, "release"), "capture reservation blocks both new actions");
            long initialLength = new FileInfo(path).Length;
            Require(SaveJournal(journal, capture, out error) && new FileInfo(path).Length == initialLength, "identical receipt retry does not append duplicate records");
            object contender = NewEntry(Guid.NewGuid().ToString("N"), OrbId, "release", "Reserved");
            Require(!SaveJournal(journal, contender, out error), "reservation rejects competing transaction for same orb");

            Set(capture, "State", "Committing");
            Set(capture, "PreparedData", Encode("captured-creature"));
            Require(SaveJournal(journal, capture, out error), "persist capture commit with frozen creature data");
            Require(IsBlocked(journal, OrbId, "capture") && IsBlocked(journal, OrbId, "release"), "capture commit blocks both new actions");
            Set(capture, "State", "Reserved");
            Require(!SaveJournal(journal, capture, out error), "commit cannot move back to reservation");
            Set(capture, "State", "Committing");
            Set(capture, "PreparedData", Encode("different-creature"));
            Require(!SaveJournal(journal, capture, out error), "prepared capture payload cannot be replaced");
            Set(capture, "PreparedData", Encode("captured-creature"));
            Set(capture, "State", "CompletedSuccess");
            Set(capture, "ResultData", Encode("capture-success"));
            Require(SaveJournal(journal, capture, out error), "persist successful capture receipt");
            Require(IsBlocked(journal, OrbId, "capture") && !IsBlocked(journal, OrbId, "release"), "successful capture permits release but rejects duplicate capture");
            Set(capture, "State", "CompletedFailure");
            Require(!SaveJournal(journal, capture, out error), "successful terminal receipt cannot become failure");

            object release = NewEntry(releaseId, OrbId, "release", "Reserved");
            Require(SaveJournal(journal, release, out error), "same orb may release its successfully captured creature");
            Require(IsBlocked(journal, OrbId, "capture") && IsBlocked(journal, OrbId, "release"), "release reservation blocks duplicate use");
            Set(release, "State", "Committing");
            Require(SaveJournal(journal, release, out error), "persist release commit");
            Set(release, "State", "CompletedSuccess");
            Set(release, "ResultData", Encode("released-creature-id"));
            Require(SaveJournal(journal, release, out error), "persist release completion");
            Require(IsBlocked(journal, OrbId, "capture") && IsBlocked(journal, OrbId, "release"), "consumed orb identity remains blocked after release completion");
            Require(!SaveJournal(journal, contender, out error), "completed release rejects another transaction for consumed identity");

            Set(release, "RequestData", Encode("changed-request"));
            Require(!SaveJournal(journal, release, out error), "transaction request is immutable");
            Set(release, "RequestData", Encode("request-" + releaseId));
            Set(release, "ResultData", Encode("another-creature-id"));
            Require(!SaveJournal(journal, release, out error), "terminal creature result is immutable");
            Set(release, "State", "Reserved");
            Require(!SaveJournal(journal, release, out error), "completed release cannot return to pending");

            object stored;
            Require(GetReceipt(journal, releaseId, out stored) && (string)Get(stored, "State") == "CompletedSuccess", "caller mutation cannot alter stored receipt");
            Set(stored, "State", "CompletedFailure");
            Require(GetReceipt(journal, releaseId, out stored) && (string)Get(stored, "State") == "CompletedSuccess", "TryGet exposes detached receipt copy");
            foreach (object copy in (IEnumerable)Get(journal, "Entries")) Set(copy, "State", "CompletedFailure");
            Require(IsBlocked(journal, OrbId, "release"), "Entries snapshots cannot unlock consumed orb");

            string failedOrb = Guid.NewGuid().ToString("N");
            object failed = NewEntry(Guid.NewGuid().ToString("N"), failedOrb, "release", "Reserved");
            Require(SaveJournal(journal, failed, out error), "reserve separate release failure fixture");
            Set(failed, "State", "CompletedFailure");
            Set(failed, "ResultData", Encode("release-failed-before-spawn"));
            Require(SaveJournal(journal, failed, out error), "record conclusive release failure");
            Require(!IsBlocked(journal, failedOrb, "capture") && !IsBlocked(journal, failedOrb, "release"), "conclusive failure releases orb for a new transaction");
            Set(failed, "State", "CompletedSuccess");
            Require(!SaveJournal(journal, failed, out error), "failure terminal receipt is immutable");
            Require(SaveJournal(journal, NewEntry(Guid.NewGuid().ToString("N"), failedOrb, "release", "Reserved"), out error), "new request after conclusive failure can reserve orb");
            Require((bool)Get(journal, "IsHealthy"), "validation rejections do not poison healthy journal");

            string deniedOrb = Guid.NewGuid().ToString("N");
            object deniedCapture = NewEntry(Guid.NewGuid().ToString("N"), deniedOrb, "capture", "Reserved");
            Require(SaveJournal(journal, deniedCapture, out error), "reserve capture before ward recheck");
            Set(deniedCapture, "State", "Committing");
            Set(deniedCapture, "PreparedData", Encode("staged-creature-before-dispatch"));
            Require(SaveJournal(journal, deniedCapture, out error), "stage capture before ward recheck");
            Set(deniedCapture, "State", "CompletedFailure");
            Set(deniedCapture, "ResultData", Encode("ward-denied-before-dispatch"));
            Require(SaveJournal(journal, deniedCapture, out error), "persist ward denial after staging but before dispatch");
            Require(!IsBlocked(journal, deniedOrb, "capture") && !IsBlocked(journal, deniedOrb, "release"), "ward-denied capture releases journal lock");
        }
        finally { ((IDisposable)journal).Dispose(); }

        // File age must not expire completion receipts on reopen. This is not a
        // simulation of the separate in-memory RPC retry/retention timer.
        File.SetLastWriteTimeUtc(path, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        journal = OpenJournal(directory, world);
        try
        {
            object restored;
            Require(GetReceipt(journal, captureId, out restored) && (string)Get(restored, "State") == "CompletedSuccess", "restart reloads completed capture");
            Require(GetReceipt(journal, releaseId, out restored) && (string)Get(restored, "ResultData") == Encode("released-creature-id"), "restart reloads exact final release result");
            Require(IsBlocked(journal, OrbId, "capture") && IsBlocked(journal, OrbId, "release"), "old persisted completion does not expire on reopen");
        }
        finally { ((IDisposable)journal).Dispose(); }

        object otherWorld = OpenJournal(directory, world + 1);
        try
        {
            object absent;
            Require(!GetReceipt(otherWorld, releaseId, out absent) && !IsBlocked(otherWorld, OrbId, "release"), "world journals isolate transaction and orb identities");
        }
        finally { ((IDisposable)otherWorld).Dispose(); }
    }

    private static void CheckJournalDamagedFiles(string directory)
    {
        const long world = 654321L;
        string path = JournalPath(directory, world);
        object journal = OpenJournal(directory, world);
        try
        {
            string error;
            Require(SaveJournal(journal, NewEntry(TransactionId, OrbId, "release", "CompletedSuccess"), out error), "write corruption detection fixture");
        }
        finally { ((IDisposable)journal).Dispose(); }
        byte[] original = File.ReadAllBytes(path);
        byte[] corrupt = (byte[])original.Clone();
        corrupt[corrupt.Length - 1] ^= 0x40;
        byte[] corruptHeader = (byte[])original.Clone();
        corruptHeader[0] ^= 0x20;
        foreach (byte[] invalid in new[] { new byte[0], original.Take(3).ToArray(), original.Take(original.Length - 1).ToArray(),
            original.Concat(new byte[] { 1 }).ToArray(), corrupt, corruptHeader })
        {
            File.WriteAllBytes(path, invalid);
            object opened;
            string error;
            Require(!TryOpenJournal(directory, world, out opened, out error) && opened == null && error.Length != 0,
                    "damaged/empty/truncated/checksum journal fails closed");
            Require(File.ReadAllBytes(path).SequenceEqual(invalid), "failed recovery preserves damaged journal evidence");
        }

        File.WriteAllBytes(JournalPath(directory, world + 1), original);
        object wrongWorld;
        string wrongWorldError;
        Require(!TryOpenJournal(directory, world + 1, out wrongWorld, out wrongWorldError) && wrongWorld == null,
                "journal copied under another world name is rejected");
        File.WriteAllBytes(path, original);
        journal = OpenJournal(directory, world);
        ((IDisposable)journal).Dispose();
        Require(true, "restoring intact same-world fixture permits journal reopen");
    }

    private static void CheckJournalWriteFailure(string directory)
    {
        const long world = 987654L;
        object journal = OpenJournal(directory, world);
        try
        {
            // Deliberately close only the backing file to exercise the actual failed-write
            // path (not just the public Dispose guard). It emulates unavailable storage,
            // not OS power loss or a partially completed disk flush.
            ((Stream)journalType.GetField("_stream", AnyInstance).GetValue(journal)).Dispose();
            string error;
            Require(!SaveJournal(journal, NewEntry(TransactionId, OrbId, "release", "Reserved"), out error) && error.Length != 0,
                    "failed durable write rejects reservation");
            object absent;
            Require(!GetReceipt(journal, TransactionId, out absent) && !(bool)Get(journal, "IsHealthy"), "failed write never publishes in-memory receipt and marks journal unhealthy");
            Require(!SaveJournal(journal, NewEntry(Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"), "capture", "Reserved"), out error),
                    "unhealthy journal blocks subsequent actions");
        }
        finally { ((IDisposable)journal).Dispose(); }

        journal = OpenJournal(directory, world);
        try
        {
            object absent;
            Require(!GetReceipt(journal, TransactionId, out absent), "reopen does not invent failed write receipt");
        }
        finally { ((IDisposable)journal).Dispose(); }
    }

    private static string JournalPath(string directory, long world) => Path.Combine(directory, world.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".journal");
    private static string Encode(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));

    private static object NewEntry(string transactionId, string orbId, string kind, string state)
    {
        object entry = Activator.CreateInstance(entryType, true);
        Set(entry, "TransactionId", transactionId);
        Set(entry, "OrbId", orbId);
        Set(entry, "Kind", kind);
        Set(entry, "State", state);
        Set(entry, "RequestData", Encode("request-" + transactionId));
        return entry;
    }

    private static object OpenJournal(string directory, long world)
    {
        object journal;
        string error;
        if (!TryOpenJournal(directory, world, out journal, out error)) throw new InvalidOperationException(error);
        return journal;
    }

    private static bool TryOpenJournal(string directory, long world, out object journal, out string error)
    {
        object[] args = { directory, world, null, null };
        bool result = (bool)journalType.GetMethod("TryOpen", AnyStatic).Invoke(null, args);
        journal = args[2];
        error = (string)args[3];
        return result;
    }

    private static bool SaveJournal(object journal, object entry, out string error)
    {
        object[] args = { entry, null };
        bool result = (bool)journalType.GetMethod("TrySave", AnyInstance).Invoke(journal, args);
        error = (string)args[1];
        return result;
    }

    private static bool GetReceipt(object journal, string transactionId, out object entry)
    {
        object[] args = { transactionId, null };
        bool result = (bool)journalType.GetMethod("TryGet", AnyInstance).Invoke(journal, args);
        entry = args[1];
        return result;
    }

    private static bool IsBlocked(object journal, string orbId, string action)
    {
        object[] args = { orbId, action, null };
        return (bool)journalType.GetMethod("TryGetBlockingAction", AnyInstance).Invoke(journal, args);
    }

    private static bool SerializePending(object state, out string text)
    {
        object[] args = { null };
        bool result = (bool)state.GetType().GetMethod("TrySerialize", AnyInstance).Invoke(state, args);
        text = (string)args[0];
        return result;
    }

    private static bool DeserializePending(string text, out object state)
    {
        object[] args = { text, null };
        bool result = (bool)pendingType.GetMethod("TryDeserialize", AnyStatic).Invoke(null, args);
        state = args[1];
        return result;
    }

    private static object Get(object value, string name) => value.GetType().GetProperty(name, AnyInstance).GetValue(value);
    private static void Set(object value, string name, object propertyValue) => value.GetType().GetProperty(name, AnyInstance).SetValue(value, propertyValue);
    private static void SetEnum(object value, string name, int number) => Set(value, name, Enum.ToObject(value.GetType().GetProperty(name, AnyInstance).PropertyType, number));
    private static object Invoke(object value, string method, params object[] args) => value.GetType().GetMethod(method, AnyInstance).Invoke(value, args);

    private static void Require(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + name);
        passed++;
        Console.WriteLine("PASS " + name);
    }
}
