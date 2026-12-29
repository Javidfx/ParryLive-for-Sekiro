<p align="center">
  <img src="./assets/ParryLive-Brush.svg" width="350" alt="Parry Live">
</p>
<p align="center">
  <img src="./assets/By-Javidfx-Loop.svg" width="220" alt="By Javidfx">
</p>
**Parry Live** is an open-source tool for customizing parries, sparks and other combat effects in Sekiro: Shadows Die Twice.

I've always wanted to change the iconic orange parry effect in Sekiro, but I could never find a mod that did exactly what I wanted. So I decided to make my own.

What started as a simple recolor ended up becoming a launcher that lets you customize your parries, sparks and a few other combat effects without having to restart the game every time you want to try a different color.

You can choose from the included presets or create your own combinations using the color wheel. Feel free to experiment and find something that matches your favorite outfit or weapon mod!
<p align="center">
  <img src="./assets/portada_mod.jpg" width="100%" alt="Parry Live Showcase">
</p>
## Features

- Real-time color customization
- Built-in color presets
- Custom color wheel
- Save and load your own presets
- No game restart required

## Download

[Nexus Mods](https://www.nexusmods.com/sekiro/mods/3083)

## Building from source

<details>
<summary>Click to expand build instructions</summary>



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

</details>

## Credits

- [EvenTorset](https://github.com/EvenTorset) — FXR WS Reloader
- [Javidfx](https://github.com/Javidfx) — Parry Live

## License

This project is licensed under the MIT License.
