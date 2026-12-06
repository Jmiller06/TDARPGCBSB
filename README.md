# Driftlanders

A co-op sandbox ARPG set in the Drift, an endless cloudy sky realm of floating
islands. Built in C# with MonoGame, on a hex grid seen in 3/4 view. Plan:
[Sandbox ARPG plan](https://claude.ai/artifact/T12ZkiS1nwYEYuFEDgYLT4).

**Start here: [monogame/README.md](monogame/README.md)** for what's in the
Milestone 0 prototype, how to run it on Windows, and how the code is laid out.

```
src/Drift.Core          Game rules in plain C#, no engine types (world gen, movement, net snapshots)
tests/Drift.Core.Tests  xUnit tests for the rules
monogame/               The MonoGame game (DriftIso.sln opens everything)
```

The rules live in `Drift.Core` so they can be unit tested and stay independent
of the engine. An earlier Godot 4 top-down version of the same prototype is
paused; it is kept on the `claude/project-thread-i10bot` branch (PR #1).
