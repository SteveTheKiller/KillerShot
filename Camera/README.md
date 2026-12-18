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
| Unsigned sha256 | `d44a395cffe7d4c5a56c16655f83df4243cf12758e6a66e281c38b7577760111` |
| Signed sha256 | Not signed yet. The 2026-12-13 signed build (`6f9339e1fa6a39990ab4ae84ea5935fffcceb32be4812e6a2e92b41cb2379ec8`) predates the first-frame fix. |
| Signature | Waiting for the Open Source Developer Stephen Riley certificate. |

The build is repeatable: the same source, compiler and SDK give the same bytes.

## After a rebuild

Sign the DLL once, commit it and update the table. `KillerShot.exe` installs only a DLL with a
valid signature, so a release with an unsigned one can't start the camera.
