# Credits and third-party components

Whispers of Balamb is an independent accessibility project by buu420. The mod's source code is provided under GNU GPL version 3. The original game belongs to its respective owners. The installer uses the player's own Steam launcher. No original game executable, assets or saves are supplied.

## Runtime and build components

- [Reloaded II 1.30.3](https://github.com/Reloaded-Project/Reloaded-II/tree/1.30.3) and Loader.IO 2.8.0. See Reloaded/ for the license, Blind Soldier loader changes, build instructions and source patches. Whispers uses a game-local profile, its own bootstrap and the installed x86 .NET 9 runtime.
- [Reloaded.Mod.Interfaces 2.5.0](https://www.nuget.org/packages/Reloaded.Mod.Interfaces/2.5.0) and [Reloaded.Memory 9.4.3](https://github.com/Reloaded-Project/Reloaded.Memory/tree/9.4.3). See Interfaces.md and ReloadedMemory.txt.
- [MinHook 1.3.4](https://github.com/TsudaKageyu/minhook/tree/v1.3.4). See Reloaded/MinHook-LICENSE.txt.
- [Prism 0.18.0](https://github.com/ethindp/prism/tree/v0.18.0), x86 build from Blind Soldier. See Prism/LICENSE, Prism/NOTICE and Prism/LICENSES for Prism and its components. The Linux (Proton) package carries a 32-bit build of [Prism 1.0](https://github.com/ethindp/prism) instead (MPL-2.0, unmodified source; see LINUX.md), and its Prism folder holds that release's notices.
- [NAudio.Core and NAudio.WinMM 2.3.0](https://github.com/naudio/NAudio). See NAudio.txt.
- [Mono.Cecil 0.11.6](https://github.com/jbevain/cecil/tree/0.11.6), used by the local launcher patcher. (in the Linux package, by the launcher starter that patches in memory). See Cecil.txt.
- Linux (Proton) package only: the [Microsoft .NET Runtime 9.0.23](https://github.com/dotnet/runtime/tree/v9.0.23) for Windows x86, unmodified except that `dotnet.exe` and `createdump.exe` are left out, in `Reloaded-II/Runtime/x86`. It is Microsoft's distributable code under its own license; see DotNet/LICENSE.txt and DotNet/ThirdPartyNotices.txt.
- [Colorful.Console 1.2.2-reloaded](https://www.nuget.org/packages/Colorful.Console/1.2.2-reloaded), [Indieteur Steam Apps Management and VDF API 1.0.5](https://github.com/Indieteur/Steam-Apps-Management-API) and [McMaster.NETCore.Plugins 2.0.0](https://github.com/natemcmaster/DotNetCorePlugins) are loader dependencies. See Colorful.txt, Indieteur.txt and Plugins.txt.

## Audio

The navigation beacon and person and object cues come from the author's Resonance accessibility work. The nearby exit cue comes from the author's Final Fantasy accessibility mods. Audio descriptions generated with ViddyScribe (https://viddyscribe.com). The movie scripts were reviewed and narrated locally. Finished audio is distributed with the mod. The code license covers the mod code. Other components retain their respective licenses.
