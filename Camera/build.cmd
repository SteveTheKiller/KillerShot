@echo off
rem Builds KillerShot.Camera.dll (x64). See README.md.
call "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cd /d "%~dp0"
set OUT=%TEMP%\KillerShot.Camera
if not exist "%OUT%" mkdir "%OUT%"
cl /nologo /std:c++20 /EHsc /O2 /MT /W3 /Brepro /DUNICODE /D_UNICODE /Fo:"%OUT%\\" /LD source.cpp /Fe:"%OUT%\KillerShot.Camera.dll" /link /Brepro /DEF:source.def mfplat.lib mf.lib mfuuid.lib mfsensorgroup.lib ole32.lib advapi32.lib propsys.lib user32.lib gdi32.lib runtimeobject.lib strmiids.lib oleaut32.lib || exit /b 1
copy /y "%OUT%\KillerShot.Camera.dll" . >nul
