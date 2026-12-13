// The frame channel between KillerShot and the camera DLL. KillerShot's side of it is
// Scenes/Core/CameraFrames.cs and Scenes/Windows/SceneCamera.cs.
// The DLL creates the section, because a normal user may not create Global\ objects. It treats
// everything in it as pixels: sizes and slot numbers are fixed or masked, never trusted.
#pragma once
#include <windows.h>
#include <sddl.h>
#include <cstdint>

// {07B65023-680B-4E42-B2F1-563623D170BB}
static const CLSID CLSID_KillerShotCamera = { 0x07b65023, 0x680b, 0x4e42, { 0xb2, 0xf1, 0x56, 0x36, 0x23, 0xd1, 0x70, 0xbb } };
#define KS_CLSID_TEXT L"{07B65023-680B-4E42-B2F1-563623D170BB}"
// The program sets this text on its camera: "<user SID>|<channel id>|<secret>", the last two as
// 32 hex digits. The user is the only one who may write pictures. The secret has to match the one
// the channel was made with, so another account cannot point a camera of its own at this channel.
static const GUID KS_CHANNEL = { 0x8de04051, 0x939f, 0x4d73, { 0x87, 0x6c, 0x4f, 0x01, 0xb7, 0xa2, 0xdc, 0xa5 } };

constexpr int KsWidth = 1920, KsHeight = 1080, KsSlots = 3;
constexpr size_t KsFrameBytes = size_t(KsWidth) * KsHeight * 3 / 2;   // NV12
constexpr uint32_t KsMagic = 0x3143534B;                               // "KSC1"
constexpr ULONGLONG KsStaleMs = 2000;

struct KsHeader
{
    volatile LONG magic;
    volatile LONG latest;                 // slot with the newest complete frame
    volatile LONG sequence[KsSlots];      // odd while a slot is being written
    volatile LONG64 heartbeat;            // GetTickCount64 at the last frame, system-wide clock
    volatile LONG frame;                  // counts up once per complete frame
    wchar_t secret[33];                   // set by the DLL when it makes the section
    // Written by the DLL and read only by tests.
    volatile LONG sourcePid, sourceSession, starts, delivered, torn;
};
constexpr size_t KsHeaderBytes = 4096;
constexpr size_t KsSectionBytes = KsHeaderBytes + KsFrameBytes * KsSlots;

inline uint8_t* KsSlot(KsHeader* header, int slot) { return reinterpret_cast<uint8_t*>(header) + KsHeaderBytes + KsFrameBytes * slot; }
