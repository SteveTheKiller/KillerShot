# KillerShot.Camera.dll

The KillerShot camera (x64). Windows 11 runs it in its camera service when Teams, Zoom or
another app opens the webcam called KillerShot, and it shows the pictures that KillerShot leaves
in shared memory. `KillerShot.exe` carries it as a resource and `Services/CameraSetup.cs`
installs it. It uses only Windows' own APIs and the C++ runtime is linked in.

| File | What it is |
| --- | --- |
| source.cpp | The camera. `KS_LOG` and `KS_TEST` switch on test builds and are never set here. |
| shared.h | The shared memory's layout. `Scenes/Core/CameraFrames.cs` and `Scenes/Windows/SceneCamera.cs` are the other side of it. |
| build.cmd | Builds the DLL with Visual Studio 2022 Build Tools and the Windows SDK. |

## Current build

| | |
| --- | --- |
| Unsigned sha256 | `478228c917c6aa7c23b2d66f151aacc6d5c73cbd263e5013ca4ba66927d38c34` |
| Signature | Not signed yet. |

The build is repeatable: the same source, compiler and SDK give the same bytes.

## After a rebuild

Sign the DLL once, commit it and update the table. `KillerShot.exe` installs only a DLL with a
valid signature, so a release with an unsigned one can't start the camera.
