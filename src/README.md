# Source Code - Run. Hide. Fight.

This folder is the root of the Unity project for the educational game
**Run. Hide. Fight.** It can be opened directly in Unity Hub.

## Contents

- `Assets/` - Scenes, scripts, prefabs, materials, and other project assets.
- `ProjectSettings/` - Unity project configuration.
- `Packages/` - Package manifest and lock file.

## Requirements

- Unity **6000.0** (Unity 6 LTS) or compatible.
- Windows 10/11 for building the Windows target.

## Opening the Project

1. Install Unity Hub and Unity 6000.0.
2. In Unity Hub, click **Add → Add project from disk** and select this `src/` folder.
3. Open the project. Unity will import the assets and regenerate the `Library/` cache on first launch.
4. Open the `Gameplay` scene from `Assets/Scenes/` and press **Play**.

## Building

Use **File → Build Settings** in the Unity Editor, select the **Windows**
platform, and click **Build**. The resulting executable matches the contents
of the `build/` folder in this attachment.