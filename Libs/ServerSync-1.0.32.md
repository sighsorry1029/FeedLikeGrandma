# Embedded ServerSync for Valheim 1.0.32

FeedLikeGrandma pins `Libs/ServerSync.dll` to the reviewed common build
`valheim-1.0.32-r2` of [blaxxun-boop/ServerSync](https://github.com/blaxxun-boop/ServerSync/tree/c57c2aa54e07cdcc7630d6068699ea781622323e)
(MIT-0), replacing [r1](ServerSync-1.0.7.md). The local review record is
`~/.codex/references/valheim/integrations/serversync/versions/valheim-1.0.32-r2/manifest.json`.

| Property | Value |
| --- | --- |
| Assembly version | `1.0.0.0` |
| File version | `1.0.0.2` |
| DLL SHA-256 | `B4228FF5275B02FB5EF3E939FB798B10E4178F84C565CEE6DC0373731A653F72` |

Both Debug and Release reference this project-local DLL. ILRepack internalizes
it into the plugin. Builds require no global reference folder or standalone
ServerSync installation.

The login buffer now implements `ISocket` directly. Only PlayFab peers use
the adapter that preserves the remote ID and releases its own temporary
compression queue. The original transport retains its queue. The mod GUID,
version checks, configuration keys, lock policy and `YamlText` identifier
remain unchanged.

## Verification on 2026-12-17

The merged Debug plugin passed the original Windows x64 client and dedicated
server API checks on Valheim 1.0.32. Four consecutive local client sessions
on one dedicated server each received 29 settings and one custom value and
completed an RPC round trip. The registered queue count stayed at zero
through every disconnect and the final garbage collection. This run used
the offline CustomSocket backend without a PlayFab manager. Live Steam and
PlayFab authentication were outside its scope.
