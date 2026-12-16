# Taming Orb effects

The mod embeds `assets/flg_orb_fx`. The two Unity prefabs use procedural shard, seal, glow and mist textures. Each action has three mono, 48 kHz sounds. Capture starts with a metallic latch and a soft pop, followed by reversed cloth and glass. Release opens with stone impact, cloth, glass and loose rock. Filtered noise and a short resonant tail supply the air and weight.

The source recordings are CC0 1.0. Place these original archives in one folder to rebake the sound bank.

- [OwlishMedia, Sound Effects Pack](https://opengameart.org/content/sound-effects-pack) — `Owlish Media Sound Effects.zip`, blanket movements 1–6.
- [rubberduck, 100 CC0 SFX](https://opengameart.org/content/100-cc0-sfx) — `100-CC0-SFX_0.zip`, glass 01–03, metal 04 and plop 02.
- [rubberduck, 75 CC0 breaking, falling and hit SFX](https://opengameart.org/content/75-cc0-breaking-falling-hit-sfx) — `sfx_breaking_and_falling.zip`, rock hit 01, glass breaks and falling rocks 01–03.

To regenerate the bundle, run these commands from the repository root with Python, NumPy, FFmpeg and Unity 6000.0.61f1 available. The builder uses an isolated temporary Unity project. Ordinary plugin builds use the checked-in bundle.

```powershell
python tools/OrbFX/Bake.py D:\Recordings D:\OrbTakes
& ./tools/OrbFX/Build.ps1 -AudioDirectory D:\OrbTakes
```
