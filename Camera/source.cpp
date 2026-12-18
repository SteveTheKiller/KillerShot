// The KillerShot camera, for Windows 11's MFCreateVirtualCamera. Windows loads it into its camera
// service, and it shows the pictures that KillerShot leaves in shared memory (shared.h).
// KS_LOG and KS_TEST are for test builds only.
#include "shared.h"
#include <string>
#include <initguid.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mferror.h>
#include <mfvirtualcamera.h>
#include <ks.h>
#include <ksmedia.h>
#include <strmif.h>
#include <ksproxy.h>
#include <propvarutil.h>
#include <wrl.h>
#include <condition_variable>
#include <cstdarg>
#include <cstdio>
#include <deque>
#include <mutex>
#include <thread>

using namespace Microsoft::WRL;
#ifdef KS_TEST
#define KS_USER_ACCESS L"GA"     // the test plays the camera service as an ordinary user
#else
#define KS_USER_ACCESS L"GRGW"
#endif
#define RET(expr) do { HRESULT hr_ = (expr); if (FAILED(hr_)) { Log("FAILED 0x%08X line %d", hr_, __LINE__); return hr_; } } while (0)

static void Log([[maybe_unused]] const char* format, ...)
{
#ifdef KS_LOG
    char text[400];
    char image[MAX_PATH] = ""; GetModuleFileNameA(nullptr, image, MAX_PATH);
    const char* name = strrchr(image, '\\'); DWORD session = 0; ProcessIdToSessionId(GetCurrentProcessId(), &session);
    int n = sprintf_s(text, "[%llu %.40s pid %lu session %lu] ", GetTickCount64(), name ? name + 1 : image, GetCurrentProcessId(), session);
    va_list args; va_start(args, format);
    n += vsprintf_s(text + n, sizeof text - n - 2, format, args);
    va_end(args);
    text[n++] = '\r'; text[n++] = '\n';
    // The folder exists only where a test made it.
    HANDLE f = CreateFileW(L"C:\\ProgramData\\KillerShotCamera\\log.txt", FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS, 0, nullptr);
    if (f == INVALID_HANDLE_VALUE) return;
    DWORD written; WriteFile(f, text, n, &written, nullptr);
    CloseHandle(f);
#endif
}

// ---------------------------------------------------------------------------------------------
class Channel
{
    HANDLE _section = nullptr;
    KsHeader* _header = nullptr;
    LONG _lastFrame = 0;
    bool _refused = false;
    std::wstring _setting;
public:
    ~Channel() { if (_header) UnmapViewOfFile(_header); if (_section) CloseHandle(_section); }

    void Use(const std::wstring& setting) { _setting = setting; }

    bool Open()
    {
        if (_header) return true;
        if (_refused) return false;
        _refused = true;   // a bad setting never gets better
        size_t a = _setting.find(L'|');
        if (a == std::wstring::npos || _setting.size() != a + 1 + 32 + 1 + 32 || _setting[a + 33] != L'|') { Log("no channel setting"); return false; }
        std::wstring user = _setting.substr(0, a), id = _setting.substr(a + 1, 32), secret = _setting.substr(a + 34);
        if ((id + secret).find_first_not_of(L"0123456789abcdef") != std::wstring::npos) return false;
        // One person's account, local, domain or Entra. Never a group such as Everyone.
        PSID sid = nullptr;
        if ((user.rfind(L"S-1-5-21-", 0) && user.rfind(L"S-1-12-1-", 0)) || !ConvertStringSidToSidW(user.c_str(), &sid)) return false;
        LocalFree(sid);
        _refused = false;

        SECURITY_ATTRIBUTES sa{ sizeof sa };
        std::wstring access = L"D:P(A;;GA;;;SY)(A;;GA;;;LS)(A;;" KS_USER_ACCESS L";;;" + user + L")";
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(access.c_str(), SDDL_REVISION_1, &sa.lpSecurityDescriptor, nullptr)) return false;
#ifdef KS_TEST
        std::wstring name = L"Local\\KillerShot.Camera." + id;
#else
        std::wstring name = L"Global\\KillerShot.Camera." + id;
#endif
        _section = CreateFileMappingW(INVALID_HANDLE_VALUE, &sa, PAGE_READWRITE, 0, DWORD(KsSectionBytes), name.c_str());
        bool made = _section && GetLastError() != ERROR_ALREADY_EXISTS;
        LocalFree(sa.lpSecurityDescriptor);
        if (!_section) { Log("section %lu", GetLastError()); return false; }
        _header = static_cast<KsHeader*>(MapViewOfFile(_section, FILE_MAP_READ | FILE_MAP_WRITE, 0, 0, KsSectionBytes));
        if (_header && made) { wcscpy_s(_header->secret, secret.c_str()); InterlockedExchange(&_header->magic, LONG(KsMagic)); }
        if (!_header || _header->magic != LONG(KsMagic) || wmemcmp(_header->secret, secret.c_str(), 33) != 0)
        {
            Log("channel refused");
            if (_header) UnmapViewOfFile(_header);
            CloseHandle(_section);
            _header = nullptr; _section = nullptr;
            return false;
        }
        _header->sourcePid = LONG(GetCurrentProcessId());
        InterlockedIncrement(&_header->starts);
        return true;
    }

    /// The sender sets the pace. Two free-running 30 fps clocks drift past each other and show one
    /// frame twice, then skip the next.
    void WaitForNew(HANDLE timer)
    {
        if (!Open()) return;
        for (int i = 0; i < 45 && _header->frame == _lastFrame; i++)
        {
            LARGE_INTEGER due; due.QuadPart = -10000;
            SetWaitableTimer(timer, &due, 0, nullptr, nullptr, FALSE);
            WaitForSingleObject(timer, 5);
        }
        _lastFrame = _header->frame;
    }

    /// Copies the newest frame as tightly packed NV12. False when nothing is being sent.
    bool Read(uint8_t* target)
    {
        if (!Open()) return false;
        ULONGLONG beat = ULONGLONG(_header->heartbeat);
        if (beat == 0 || GetTickCount64() - beat > KsStaleMs) return false;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            int slot = int(ULONG(_header->latest) % KsSlots);
            LONG before = InterlockedCompareExchange(&_header->sequence[slot], 0, 0);
            if (before & 1) continue;
            memcpy(target, KsSlot(_header, slot), KsFrameBytes);
            _filled = target;
            MemoryBarrier();
            if (_header->sequence[slot] == before) { InterlockedIncrement(&_header->delivered); return true; }
            InterlockedIncrement(&_header->torn);
        }
        // A torn frame, or the last one sent again, still beats no frame; a buffer nothing was ever
        // copied into holds no picture at all, so that one gets the placeholder.
        return _filled == target;
    }

    const uint8_t* _filled = nullptr;
};

static void Placeholder(uint8_t* nv12)
{
    memset(nv12, 32, size_t(KsWidth) * KsHeight);
    memset(nv12 + size_t(KsWidth) * KsHeight, 128, size_t(KsWidth) * KsHeight / 2);
}

/// NV12 at the channel's size to NV12 or YUY2 at the negotiated size.
static void Convert(const uint8_t* src, bool yuy2, int w, int h, uint8_t* dst, LONG pitch)
{
    const uint8_t* chroma = src + size_t(KsWidth) * KsHeight;
    for (int y = 0; y < h; y++)
    {
        int sy = y * KsHeight / h;
        const uint8_t* luma = src + size_t(sy) * KsWidth;
        const uint8_t* uv = chroma + size_t(sy / 2) * KsWidth;
        uint8_t* row = dst + ptrdiff_t(y) * pitch;
        if (!yuy2)
        {
            if (w == KsWidth) memcpy(row, luma, w);
            else for (int x = 0; x < w; x++) row[x] = luma[x * KsWidth / w];
            continue;
        }
        for (int x = 0; x < w; x += 2)
        {
            int sx = x * KsWidth / w, c = sx & ~1;
            row[x * 2] = luma[sx]; row[x * 2 + 1] = uv[c];
            row[x * 2 + 2] = luma[(x + 1) * KsWidth / w]; row[x * 2 + 3] = uv[c + 1];
        }
    }
    if (yuy2) return;
    for (int y = 0; y < h / 2; y++)
    {
        const uint8_t* uv = chroma + size_t(y * KsHeight / h) * KsWidth;
        uint8_t* row = dst + ptrdiff_t(h + y) * pitch;
        if (w == KsWidth) memcpy(row, uv, w);
        else for (int x = 0; x < w; x += 2) { int c = (x * KsWidth / w) & ~1; row[x] = uv[c]; row[x + 1] = uv[c + 1]; }
    }
}

static HRESULT MakeType(const GUID& subtype, UINT32 w, UINT32 h, IMFMediaType** out)
{
    ComPtr<IMFMediaType> type;
    bool yuy2 = subtype == MFVideoFormat_YUY2;
    RET(MFCreateMediaType(&type));
    RET(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    RET(type->SetGUID(MF_MT_SUBTYPE, subtype));
    RET(MFSetAttributeSize(type.Get(), MF_MT_FRAME_SIZE, w, h));
    RET(MFSetAttributeRatio(type.Get(), MF_MT_FRAME_RATE, 30, 1));
    RET(MFSetAttributeRatio(type.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
    RET(type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive));
    RET(type->SetUINT32(MF_MT_ALL_SAMPLES_INDEPENDENT, TRUE));
    RET(type->SetUINT32(MF_MT_FIXED_SIZE_SAMPLES, TRUE));
    RET(type->SetUINT32(MF_MT_DEFAULT_STRIDE, yuy2 ? w * 2 : w));
    RET(type->SetUINT32(MF_MT_SAMPLE_SIZE, yuy2 ? w * h * 2 : w * h * 3 / 2));
    RET(type->SetUINT32(MF_MT_VIDEO_NOMINAL_RANGE, MFNominalRange_16_235));
    RET(type->SetUINT32(MF_MT_YUV_MATRIX, MFVideoTransferMatrix_BT709));
    RET(type->SetUINT32(MF_MT_VIDEO_PRIMARIES, MFVideoPrimaries_BT709));
    RET(type->SetUINT32(MF_MT_TRANSFER_FUNCTION, MFVideoTransFunc_709));
    *out = type.Detach();
    return S_OK;
}

// ---------------------------------------------------------------------------------------------
class Stream : public RuntimeClass<RuntimeClassFlags<ClassicCom>, ChainInterfaces<IMFMediaStream2, IMFMediaStream, IMFMediaEventGenerator>, IKsControl>
{
    std::mutex _lock;
    std::condition_variable _wake;
    std::deque<ComPtr<IUnknown>> _tokens;
    std::thread _worker;
    bool _running = false, _shutdown = false, _yuy2 = false;
    UINT32 _width = KsWidth, _height = KsHeight;
    ComPtr<IMFMediaEventQueue> _events;
    ComPtr<IMFStreamDescriptor> _descriptor;
    ComPtr<IMFAttributes> _attributes;
    IMFMediaSource* _source = nullptr;   // not owned; cleared by Shutdown
    Channel _channel;

    void Work()
    {
        MFStartup(MF_VERSION);
        HANDLE timer = CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        std::unique_ptr<uint8_t[]> frame(new uint8_t[KsFrameBytes]);
        LONGLONG next = 0;
        while (true)
        {
            ComPtr<IUnknown> token;
            bool yuy2; UINT32 w, h;
            ComPtr<IMFMediaEventQueue> events;
            {
                std::unique_lock hold(_lock);
                _wake.wait(hold, [&] { return _shutdown || !_running || !_tokens.empty(); });
                if (_shutdown || !_running) break;
                token = _tokens.front(); _tokens.pop_front();
                yuy2 = _yuy2; w = _width; h = _height; events = _events;
            }
            LONGLONG now = MFGetSystemTime();
            if (next < now - 333333 * 3) next = now;
            // Never faster than about 36 fps, however fast frames arrive.
            if (timer && next > now)
            {
                LARGE_INTEGER due; due.QuadPart = now - next;
                SetWaitableTimer(timer, &due, 0, nullptr, nullptr, FALSE);
                WaitForSingleObject(timer, 100);
            }
            if (timer) _channel.WaitForNew(timer);
            next = MFGetSystemTime() + 280000;
            if (!_channel.Read(frame.get())) Placeholder(frame.get());
            HRESULT hr = Deliver(events.Get(), token.Get(), frame.get(), yuy2, w, h);
            if (FAILED(hr)) Log("deliver 0x%08X", hr);
        }
        if (timer) CloseHandle(timer);
        MFShutdown();
    }

    static HRESULT Deliver(IMFMediaEventQueue* events, IUnknown* token, const uint8_t* frame, bool yuy2, UINT32 w, UINT32 h)
    {
        ComPtr<IMFSample> sample; ComPtr<IMFMediaBuffer> buffer; ComPtr<IMF2DBuffer2> flat;
        RET(MFCreateSample(&sample));
        RET(MFCreate2DMediaBuffer(w, h, yuy2 ? MFVideoFormat_YUY2.Data1 : MFVideoFormat_NV12.Data1, FALSE, &buffer));
        RET(buffer.As(&flat));
        BYTE* pixels; LONG pitch; BYTE* start; DWORD length;
        RET(flat->Lock2DSize(MF2DBuffer_LockFlags_Write, &pixels, &pitch, &start, &length));
        Convert(frame, yuy2, int(w), int(h), pixels, pitch);
        flat->Unlock2D();
        RET(flat->GetContiguousLength(&length));
        RET(buffer->SetCurrentLength(length));
        RET(sample->AddBuffer(buffer.Get()));
        RET(sample->SetSampleTime(MFGetSystemTime()));
        RET(sample->SetSampleDuration(333333));
        if (token) RET(sample->SetUnknown(MFSampleExtension_Token, token));
        return events->QueueEventParamUnk(MEMediaSample, GUID_NULL, S_OK, sample.Get());
    }

    void Join() { if (_worker.joinable()) _worker.join(); }

public:
    ~Stream() { { std::lock_guard hold(_lock); _shutdown = true; } _wake.notify_all(); Join(); }

    HRESULT Initialize(IMFMediaSource* source, const std::wstring& channel)
    {
        _source = source;
        _channel.Use(channel);
        RET(MFCreateEventQueue(&_events));
        ComPtr<IMFMediaType> types[4];
        RET(MakeType(MFVideoFormat_NV12, 1920, 1080, &types[0]));
        RET(MakeType(MFVideoFormat_NV12, 1280, 720, &types[1]));
        RET(MakeType(MFVideoFormat_YUY2, 1920, 1080, &types[2]));
        RET(MakeType(MFVideoFormat_YUY2, 1280, 720, &types[3]));
        IMFMediaType* raw[4] = { types[0].Get(), types[1].Get(), types[2].Get(), types[3].Get() };
        RET(MFCreateStreamDescriptor(0, 4, raw, &_descriptor));
        ComPtr<IMFMediaTypeHandler> handler;
        RET(_descriptor->GetMediaTypeHandler(&handler));
        RET(handler->SetCurrentMediaType(raw[0]));
        RET(MFCreateAttributes(&_attributes, 4));
        for (IMFAttributes* a : { _attributes.Get(), static_cast<IMFAttributes*>(_descriptor.Get()) })
        {
            RET(a->SetGUID(MF_DEVICESTREAM_STREAM_CATEGORY, PINNAME_VIDEO_CAPTURE));
            RET(a->SetUINT32(MF_DEVICESTREAM_STREAM_ID, 0));
            RET(a->SetUINT32(MF_DEVICESTREAM_FRAMESERVER_SHARED, 1));
            RET(a->SetUINT32(MF_DEVICESTREAM_ATTRIBUTE_FRAMESOURCE_TYPES, MFFrameSourceTypes_Color));
        }
        return S_OK;
    }

    IMFStreamDescriptor* Descriptor() { return _descriptor.Get(); }
    IMFAttributes* Attributes() { return _attributes.Get(); }

    HRESULT Run(IMFStreamDescriptor* chosen, const PROPVARIANT* at)
    {
        if (chosen)
        {
            ComPtr<IMFMediaTypeHandler> handler; ComPtr<IMFMediaType> type; GUID subtype; UINT32 w, h;
            RET(chosen->GetMediaTypeHandler(&handler));
            RET(handler->GetCurrentMediaType(&type));
            RET(type->GetGUID(MF_MT_SUBTYPE, &subtype));
            RET(MFGetAttributeSize(type.Get(), MF_MT_FRAME_SIZE, &w, &h));
            bool yuy2 = subtype == MFVideoFormat_YUY2;
            if ((!yuy2 && subtype != MFVideoFormat_NV12) || !((w == 1920 && h == 1080) || (w == 1280 && h == 720))) return MF_E_INVALIDMEDIATYPE;
            std::lock_guard hold(_lock);
            _yuy2 = yuy2; _width = w; _height = h;
            Log("start %s %ux%u", yuy2 ? "YUY2" : "NV12", w, h);
        }
        {
            std::lock_guard hold(_lock);
            if (_shutdown) return MF_E_SHUTDOWN;
            if (_running) return S_OK;
        }
        Join();
        std::lock_guard hold(_lock);
        _running = true;
        _worker = std::thread([this] { Work(); });
        return at ? _events->QueueEventParamVar(MEStreamStarted, GUID_NULL, S_OK, at) : S_OK;
    }

    HRESULT Halt(const PROPVARIANT* at)
    {
        { std::lock_guard hold(_lock); _running = false; _tokens.clear(); }
        _wake.notify_all();
        Join();
        return at ? _events->QueueEventParamVar(MEStreamStopped, GUID_NULL, S_OK, at) : S_OK;
    }

    void Close()
    {
        { std::lock_guard hold(_lock); if (_shutdown) return; _shutdown = true; _running = false; _tokens.clear(); _source = nullptr; }
        _wake.notify_all();
        Join();
        _events->Shutdown();
    }

    // IMFMediaEventGenerator. The queue has its own lock and reports MF_E_SHUTDOWN itself.
    IFACEMETHODIMP BeginGetEvent(IMFAsyncCallback* cb, IUnknown* state) override { return _events->BeginGetEvent(cb, state); }
    IFACEMETHODIMP EndGetEvent(IMFAsyncResult* r, IMFMediaEvent** e) override { return _events->EndGetEvent(r, e); }
    IFACEMETHODIMP GetEvent(DWORD flags, IMFMediaEvent** e) override { return _events->GetEvent(flags, e); }
    IFACEMETHODIMP QueueEvent(MediaEventType t, REFGUID g, HRESULT hr, const PROPVARIANT* v) override { return _events->QueueEventParamVar(t, g, hr, v); }

    IFACEMETHODIMP GetMediaSource(IMFMediaSource** out) override
    {
        if (!out) return E_POINTER;
        *out = nullptr;
        std::lock_guard hold(_lock);
        if (!_source) return MF_E_SHUTDOWN;
        (*out = _source)->AddRef();
        return S_OK;
    }
    IFACEMETHODIMP GetStreamDescriptor(IMFStreamDescriptor** out) override
    {
        if (!out) return E_POINTER;
        (*out = _descriptor.Get())->AddRef();
        return S_OK;
    }
    IFACEMETHODIMP RequestSample(IUnknown* token) override
    {
        {
            std::lock_guard hold(_lock);
            if (_shutdown) return MF_E_SHUTDOWN;
            if (!_running) return MF_E_INVALIDREQUEST;
            _tokens.push_back(token);
        }
        _wake.notify_all();
        return S_OK;
    }
    IFACEMETHODIMP SetStreamState(MF_STREAM_STATE state) override
    {
        if (state == MF_STREAM_STATE_RUNNING) return Run(nullptr, nullptr);
        if (state == MF_STREAM_STATE_STOPPED) return Halt(nullptr);
        return MF_E_INVALID_STATE_TRANSITION;
    }
    IFACEMETHODIMP GetStreamState(MF_STREAM_STATE* state) override
    {
        if (!state) return E_POINTER;
        std::lock_guard hold(_lock);
        *state = _running ? MF_STREAM_STATE_RUNNING : MF_STREAM_STATE_STOPPED;
        return S_OK;
    }

    IFACEMETHODIMP KsProperty(PKSPROPERTY, ULONG, LPVOID, ULONG, ULONG*) override { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
    IFACEMETHODIMP KsMethod(PKSMETHOD, ULONG, LPVOID, ULONG, ULONG*) override { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
    IFACEMETHODIMP KsEvent(PKSEVENT, ULONG, LPVOID, ULONG, ULONG*) override { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
};

// ---------------------------------------------------------------------------------------------
class Source : public RuntimeClass<RuntimeClassFlags<ClassicCom>, ChainInterfaces<IMFMediaSourceEx, IMFMediaSource, IMFMediaEventGenerator>, IMFGetService, IKsControl>
{
    std::mutex _lock;
    bool _shutdown = false, _started = false, _seen = false;
    ComPtr<IMFMediaEventQueue> _events;
    ComPtr<IMFAttributes> _attributes;
    ComPtr<Stream> _stream;
    ComPtr<IMFPresentationDescriptor> _presentation;

public:
    ~Source() { Shutdown(); }

    HRESULT Initialize(IMFAttributes* from)
    {
        RET(MFCreateEventQueue(&_events));
        RET(MFCreateAttributes(&_attributes, 4));
        if (from) RET(from->CopyAllItems(_attributes.Get()));
        ComPtr<IMFSensorProfileCollection> profiles; ComPtr<IMFSensorProfile> profile;
        RET(MFCreateSensorProfileCollection(&profiles));
        RET(MFCreateSensorProfile(KSCAMERAPROFILE_Legacy, 0, nullptr, &profile));
        RET(profile->AddProfileFilter(0, L"((RES==;FRT<=30,1;SUT==))"));
        RET(profiles->AddProfile(profile.Get()));
        RET(_attributes->SetUnknown(MF_DEVICEMFT_SENSORPROFILE_COLLECTION, profiles.Get()));
        RET(MakeAndInitialize<Stream>(&_stream));
        wchar_t channel[300] = L"";   // absent: the camera shows its plain picture
        _attributes->GetString(KS_CHANNEL, channel, ARRAYSIZE(channel), nullptr);
        Log("channel setting %s", channel[0] ? "arrived" : "missing");
        RET(_stream->Initialize(this, channel));
        IMFStreamDescriptor* descriptor = _stream->Descriptor();
        RET(MFCreatePresentationDescriptor(1, &descriptor, &_presentation));
        return _presentation->SelectStream(0);
    }

    IFACEMETHODIMP BeginGetEvent(IMFAsyncCallback* cb, IUnknown* state) override { return _events->BeginGetEvent(cb, state); }
    IFACEMETHODIMP EndGetEvent(IMFAsyncResult* r, IMFMediaEvent** e) override { return _events->EndGetEvent(r, e); }
    IFACEMETHODIMP GetEvent(DWORD flags, IMFMediaEvent** e) override { return _events->GetEvent(flags, e); }
    IFACEMETHODIMP QueueEvent(MediaEventType t, REFGUID g, HRESULT hr, const PROPVARIANT* v) override { return _events->QueueEventParamVar(t, g, hr, v); }

    IFACEMETHODIMP GetCharacteristics(DWORD* flags) override
    {
        if (!flags) return E_POINTER;
        std::lock_guard hold(_lock);
        if (_shutdown) return MF_E_SHUTDOWN;
        *flags = MFMEDIASOURCE_IS_LIVE;
        return S_OK;
    }
    IFACEMETHODIMP CreatePresentationDescriptor(IMFPresentationDescriptor** out) override
    {
        if (!out) return E_POINTER;
        *out = nullptr;
        std::lock_guard hold(_lock);
        if (_shutdown) return MF_E_SHUTDOWN;
        return _presentation->Clone(out);
    }
    IFACEMETHODIMP Start(IMFPresentationDescriptor* pd, const GUID* format, const PROPVARIANT* position) override
    {
        if (!pd || !position) return E_INVALIDARG;
        if (format && *format != GUID_NULL) return MF_E_UNSUPPORTED_TIME_FORMAT;
        std::lock_guard hold(_lock);
        if (_shutdown) return MF_E_SHUTDOWN;
        PROPVARIANT time; InitPropVariantFromInt64(MFGetSystemTime(), &time);
        BOOL selected = FALSE; ComPtr<IMFStreamDescriptor> chosen;
        RET(pd->GetStreamDescriptorByIndex(0, &selected, &chosen));
        RET(_events->QueueEventParamVar(MESourceStarted, GUID_NULL, S_OK, &time));
        if (selected)
        {
            RET(_events->QueueEventParamUnk(_seen ? MEUpdatedStream : MENewStream, GUID_NULL, S_OK, static_cast<IMFMediaStream2*>(_stream.Get())));
            _seen = true;
            if (_started) RET(_stream->Halt(nullptr));
            RET(_stream->Run(chosen.Get(), &time));
        }
        _started = true;
        return S_OK;
    }
    IFACEMETHODIMP Stop() override
    {
        std::lock_guard hold(_lock);
        if (_shutdown) return MF_E_SHUTDOWN;
        PROPVARIANT time; InitPropVariantFromInt64(MFGetSystemTime(), &time);
        RET(_stream->Halt(&time));
        _started = false;
        Log("stop");
        return _events->QueueEventParamVar(MESourceStopped, GUID_NULL, S_OK, &time);
    }
    IFACEMETHODIMP Pause() override { return MF_E_INVALID_STATE_TRANSITION; }
    IFACEMETHODIMP Shutdown() override
    {
        std::lock_guard hold(_lock);
        if (_shutdown) return MF_E_SHUTDOWN;
        _shutdown = true;
        if (_stream) _stream->Close();
        if (_events) _events->Shutdown();
        return S_OK;
    }

    IFACEMETHODIMP GetSourceAttributes(IMFAttributes** out) override
    {
        if (!out) return E_POINTER;
        (*out = _attributes.Get())->AddRef();
        return S_OK;
    }
    IFACEMETHODIMP GetStreamAttributes(DWORD id, IMFAttributes** out) override
    {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (id != 0) return MF_E_INVALIDSTREAMNUMBER;
        (*out = _stream->Attributes())->AddRef();
        return S_OK;
    }
    IFACEMETHODIMP SetD3DManager(IUnknown*) override { return S_OK; }   // frames stay in system memory

    IFACEMETHODIMP GetService(REFGUID, REFIID, LPVOID* out) override { if (!out) return E_POINTER; *out = nullptr; return MF_E_UNSUPPORTED_SERVICE; }
    IFACEMETHODIMP KsProperty(PKSPROPERTY, ULONG, LPVOID, ULONG, ULONG*) override { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
    IFACEMETHODIMP KsMethod(PKSMETHOD, ULONG, LPVOID, ULONG, ULONG*) override { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
    IFACEMETHODIMP KsEvent(PKSEVENT, ULONG, LPVOID, ULONG, ULONG*) override { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
};

// ---------------------------------------------------------------------------------------------
#define FWD(name, params, args) IFACEMETHODIMP name params override { return _inner->name args; }
class Activate : public RuntimeClass<RuntimeClassFlags<ClassicCom>, ChainInterfaces<IMFActivate, IMFAttributes>>
{
    ComPtr<IMFAttributes> _inner;
    ComPtr<Source> _source;
    std::mutex _lock;
public:
    HRESULT RuntimeClassInitialize() { return MFCreateAttributes(&_inner, 4); }

    IFACEMETHODIMP ActivateObject(REFIID iid, void** out) override
    {
        if (!out) return E_POINTER;
        *out = nullptr;
        std::lock_guard hold(_lock);
        DWORD flags;
        if (!_source || FAILED(_source->GetCharacteristics(&flags)))
        {
            ComPtr<Source> made;
            RET(MakeAndInitialize<Source>(&made));
            RET(made->Initialize(_inner.Get()));
            _source = made;
            Log("activated");
        }
        return _source.CopyTo(iid, out);
    }
    IFACEMETHODIMP ShutdownObject() override { return E_NOTIMPL; }
    IFACEMETHODIMP DetachObject() override { return E_NOTIMPL; }

    FWD(GetItem, (REFGUID k, PROPVARIANT* v), (k, v))
    FWD(GetItemType, (REFGUID k, MF_ATTRIBUTE_TYPE* t), (k, t))
    FWD(CompareItem, (REFGUID k, REFPROPVARIANT v, BOOL* r), (k, v, r))
    FWD(Compare, (IMFAttributes* a, MF_ATTRIBUTES_MATCH_TYPE t, BOOL* r), (a, t, r))
    FWD(GetUINT32, (REFGUID k, UINT32* v), (k, v))
    FWD(GetUINT64, (REFGUID k, UINT64* v), (k, v))
    FWD(GetDouble, (REFGUID k, double* v), (k, v))
    FWD(GetGUID, (REFGUID k, GUID* v), (k, v))
    FWD(GetStringLength, (REFGUID k, UINT32* n), (k, n))
    FWD(GetString, (REFGUID k, LPWSTR v, UINT32 c, UINT32* n), (k, v, c, n))
    FWD(GetAllocatedString, (REFGUID k, LPWSTR* v, UINT32* n), (k, v, n))
    FWD(GetBlobSize, (REFGUID k, UINT32* n), (k, n))
    FWD(GetBlob, (REFGUID k, UINT8* b, UINT32 c, UINT32* n), (k, b, c, n))
    FWD(GetAllocatedBlob, (REFGUID k, UINT8** b, UINT32* n), (k, b, n))
    FWD(GetUnknown, (REFGUID k, REFIID i, LPVOID* o), (k, i, o))
    FWD(SetItem, (REFGUID k, REFPROPVARIANT v), (k, v))
    FWD(DeleteItem, (REFGUID k), (k))
    FWD(DeleteAllItems, (), ())
    FWD(SetUINT32, (REFGUID k, UINT32 v), (k, v))
    FWD(SetUINT64, (REFGUID k, UINT64 v), (k, v))
    FWD(SetDouble, (REFGUID k, double v), (k, v))
    FWD(SetGUID, (REFGUID k, REFGUID v), (k, v))
    FWD(SetString, (REFGUID k, LPCWSTR v), (k, v))
    FWD(SetBlob, (REFGUID k, const UINT8* b, UINT32 n), (k, b, n))
    FWD(SetUnknown, (REFGUID k, IUnknown* u), (k, u))
    FWD(LockStore, (), ())
    FWD(UnlockStore, (), ())
    FWD(GetCount, (UINT32* n), (n))
    FWD(GetItemByIndex, (UINT32 i, GUID* k, PROPVARIANT* v), (i, k, v))
    FWD(CopyAllItems, (IMFAttributes* d), (d))
};

// ---------------------------------------------------------------------------------------------
class Factory : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IClassFactory>
{
public:
    IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID iid, void** out) override
    {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (outer) return CLASS_E_NOAGGREGATION;
        ComPtr<Activate> activate;
        RET(MakeAndInitialize<Activate>(&activate));
        return activate.CopyTo(iid, out);
    }
    IFACEMETHODIMP LockServer(BOOL lock) override { auto& m = Module<InProc>::GetModule(); lock ? m.IncrementObjectCount() : m.DecrementObjectCount(); return S_OK; }
};

static HMODULE g_module;
BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID) { if (reason == DLL_PROCESS_ATTACH) { g_module = module; DisableThreadLibraryCalls(module); } return TRUE; }
STDAPI DllCanUnloadNow() { return Module<InProc>::GetModule().Terminate() ? S_OK : S_FALSE; }
STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** out)
{
    if (!out) return E_POINTER;
    *out = nullptr;
    if (clsid != CLSID_KillerShotCamera) return CLASS_E_CLASSNOTAVAILABLE;
    auto factory = Make<Factory>();
    return factory ? factory.CopyTo(iid, out) : E_OUTOFMEMORY;
}
