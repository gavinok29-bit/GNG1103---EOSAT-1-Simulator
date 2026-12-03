# GNG1103

A Unity VR project for GNG 1103 (University of Ottawa).
By: Gavin Okumura, Justin Sung, Anna Seibel, Olivia Kalombo

https://github.com/user-attachments/assets/3038ffec-f0ca-493c-8316-e2408a6aac63

## Requirements

- **Unity 6000.6.3f1**. Install this exact version through Unity Hub.
- An OpenXR-compatible headset (optional, for testing in VR)

## Getting started

1. Clone the repo: `git clone https://github.com/gavinok29-bit/GNG1103-EOSAT-1-Simulator.git`
2. In Unity Hub, click **Add > Add project from disk** and select the cloned folder.
3. Open the project. The first import rebuilds the `Library/` folder, which can take a few minutes.
4. Open `Assets/StartingScreen.unity` to start from the main menu. `Assets/Scenes/SampleScene.unity` is the scene listed in Build Settings.

## Project structure

| Folder | Contents |
| --- | --- |
| `Assets/Scenes` | Project scenes |
| `Assets/Scripts` | Our C# scripts |
| `Assets/StartingScreen` | Start menu assets |
| `Assets/ParallelCascades` | Procedural planet generation (third-party asset) |
| `Assets/EarthRendering Free`, `Assets/StarfieldMaterials` | Earth and starfield visuals (third-party assets) |
| `Assets/QuickOutline` | Object outline effect (third-party asset) |
| `Assets/XR`, `Assets/XRI`, `Assets/Samples` | XR Interaction Toolkit settings and starter assets |
| `Packages/` | Package manifest (URP, XR Interaction Toolkit 3.6, OpenXR, Input System) |
| `ProjectSettings/` | Unity project settings |

## Passthrough in the pause menu

While the pause menu is open, the simulation is hidden and you see your real room around the menu (headset passthrough), or your webcam on desktop.

- It uses the Unity OpenXR Meta package (`com.unity.xr.meta-openxr`). On first import, the project turns on **Meta Quest: Session** and **Meta Quest: Camera (Passthrough)** in Project Settings > XR Plug-in Management > OpenXR. To run that again, use **Tools > EOSAT-1 > Set Up Passthrough (Meta OpenXR)**.
- Over Quest Link, open the Meta Horizon Link app on the PC. Go to **Settings > Developer**, turn on **Developer runtime features**, then turn on **Pass-through over Meta Horizon Link**.
- Passthrough only shows in the headset, not in Unity's Game view.

## Notes

- `Library/`, `Temp/`, `Logs/`, `UserSettings/`, and the generated `.csproj`/`.sln` files are ignored. Unity regenerates them.
- Keep binary files under 100 MB, which is GitHub's per-file limit. Use Git LFS for anything larger.
