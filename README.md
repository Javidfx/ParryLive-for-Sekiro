# Parry Live - Nexus Mods review
Sekiro mod 3083, file 10441 | javidfx791
https://www.nexusmods.com/sekiro/mods/3083

## Build on 64-bit Windows
Use PowerShell 7.6 and .NET Framework 4.8 with the 64-bit Framework C# compiler.
Extract the source ZIP. Open PowerShell in the folder containing this README.
Run:

    .\Build.ps1

Output: outputs\ParryLive.exe. This offline code review build compiles the final
work\Live2.cs and embeds the two JSON files. No game or download is required.
The review build lacks effect data by default and is unsuitable for gameplay.

## Rebuild with the submitted effects
Use a fresh extraction. From the same folder run these commands, replacing
the example path with the extracted executable from the submitted mod:

    .\RestoreEffects.ps1 -Exe "C:\Review\ParryLive.exe"
    .\Build.ps1

RestoreEffects reads embedded FXR data from the PE file without executing it.
It accepts only the local release SHA-256:
B34E4746BB75BFA3DDC2E16D78F4B4482AAF32D6D4745D01C3FDDFCB0388E2E4
If the submitted file differs, please request the matching inputs from the author.
The original rainbow.ico is optional for Build.ps1. The icon and game resources
are omitted from this source distribution. Expect a different binary hash.

## Original workflow
work\build58.ps1 is the unmodified original. It combines Portable.cs and ui.cs
into Live2.cs. To use it after restoring the FXR files, supply the original
work\rainbow.ico, create outputs and run .\work\build58.ps1 from the README
folder in PowerShell 7.6. This regenerates Live2.cs. Build.ps1 instead uses
the supplied combined source directly with the same compiler and FXR filter.

## Runtime
The launcher uses EvenTorset's FXR WS Reloader for live effects over localhost
(port 24621). If missing or invalid, it downloads the dependency from
https://github.com/EvenTorset/fxr-ws-reloader/releases/tag/v3.3.1
and checks SHA-256 values for the archive and components. See work/Live2.cs.
The reloader is not required for compilation. Development used OpenAI Codex.
