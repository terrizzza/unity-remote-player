// Hardware H.264: copies a Unity texture on the GPU into a pixel buffer and hands it to
// VideoToolbox, so frames never reach the CPU uncompressed. Also keeps the Editor's own windows from slowing the
// stream down (see RPV_HoldWindows). Build with build.sh.
#import <AppKit/AppKit.h>
#import <CoreVideo/CoreVideo.h>
#import <Metal/Metal.h>
#import <QuartzCore/QuartzCore.h>
#import <VideoToolbox/VideoToolbox.h>
#import <objc/runtime.h>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <deque>
#include <mutex>
#include <unordered_map>
#include <vector>
#include "IUnityGraphicsMetal.h"

struct Job { id<MTLTexture> texture; double time; bool key; int bitrate, fps, stream; };
struct Packet { std::vector<uint8_t> data; double time; bool key; int stream; };
struct Frame { double time; int stream; };

static const int StreamCount = 2; // independent pictures, each with its own size, bit rate and key frames

static IUnityGraphicsMetalV2* metal;
static std::mutex lock;
static std::condition_variable ready;
static std::deque<Job> jobs;       // game thread -> render thread
static std::deque<Packet> packets; // encoder -> sender thread
static std::atomic<int> encoding[StreamCount]; // jobs accepted and not turned into a packet yet
static dispatch_queue_t encodeQueue = dispatch_queue_create("com.terrizzza.remoteplayer.video", DISPATCH_QUEUE_SERIAL);

// Encode queue only.
static struct Session { VTCompressionSessionRef session; int w, h, bitrate; } sessions[StreamCount];

// Render thread only.
static struct Pool { CVPixelBufferPoolRef pool; int w, h; } pools[StreamCount];
static CVMetalTextureCacheRef cache;

/// Declares in the sequence header that frames are never reordered. VideoToolbox leaves it out, and browsers then hold
/// back a dozen frames just in case. The header ends with that flag (0), a stop bit and zeros.
static void DeclareNoReordering(std::vector<uint8_t>& set)
{
    size_t bits = set.size() * 8;
    auto get = [&](size_t i) { return set[i / 8] >> (7 - i % 8) & 1; };
    while (bits && !get(bits - 1)) bits--;
    if (bits < 2 || get(bits - 2)) return; // already declared
    bits -= 2;
    set.resize((bits + 7) / 8);
    if (bits % 8) set.back() &= 0xFF << (8 - bits % 8);
    // flag, motion vectors over edges, no byte or bit limits, vectors up to 2^16, 0 reordered frames, 1 buffered, stop bit
    for (const char* b = "1" "1" "1" "1" "000010001" "000010001" "1" "010" "1"; *b; b++, bits++)
    {
        if (bits % 8 == 0) set.push_back(0);
        if (*b == '1') set.back() |= 0x80 >> bits % 8;
    }
}

static void OnEncoded(void*, void* frame, OSStatus status, VTEncodeInfoFlags, CMSampleBufferRef sample)
{
    Frame* f = (Frame*)frame;
    Packet p { {}, f->time, false, f->stream };
    delete f;
    if (status == noErr && sample && CMSampleBufferDataIsReady(sample))
    {
        static const uint8_t start[] = { 0, 0, 0, 1 };
        auto info = CMSampleBufferGetSampleAttachmentsArray(sample, false);
        p.key = !info || !CFDictionaryContainsKey((CFDictionaryRef)CFArrayGetValueAtIndex(info, 0), kCMSampleAttachmentKey_NotSync);
        size_t length = 0;
        auto block = CMSampleBufferGetDataBuffer(sample);
        if (block) length = CMBlockBufferGetDataLength(block);
        if (p.key)
        {
            auto format = CMSampleBufferGetFormatDescription(sample);
            size_t count = 0;
            CMVideoFormatDescriptionGetH264ParameterSetAtIndex(format, 0, nullptr, nullptr, &count, nullptr);
            for (size_t i = 0; i < count; i++)
            {
                const uint8_t* set; size_t size;
                if (CMVideoFormatDescriptionGetH264ParameterSetAtIndex(format, i, &set, &size, nullptr, nullptr) != noErr) continue;
                p.data.insert(p.data.end(), start, start + 4);
                std::vector<uint8_t> bytes(set, set + size);
                if (i == 0) DeclareNoReordering(bytes);
                p.data.insert(p.data.end(), bytes.begin(), bytes.end());
            }
        }
        size_t at = p.data.size();
        p.data.resize(at + length);
        if (length && CMBlockBufferCopyDataBytes(block, 0, length, p.data.data() + at) == noErr)
            for (size_t end = p.data.size(); at + 4 <= end;) // 4-byte lengths become start codes
            {
                uint8_t* d = p.data.data() + at;
                size_t size = (size_t)d[0] << 24 | d[1] << 16 | d[2] << 8 | d[3];
                memcpy(d, start, 4);
                at += 4 + size;
            }
        else p.data.clear();
    }
    encoding[p.stream]--;
    if (p.data.empty()) return;
    {
        std::lock_guard<std::mutex> g(lock);
        packets.push_back(std::move(p));
    }
    ready.notify_one();
}

static bool PrepareSession(Session& s, int w, int h, int bitrate, int fps)
{
    auto& session = s.session;
    if (session && (w != s.w || h != s.h))
    {
        VTCompressionSessionInvalidate(session);
        CFRelease(session);
        session = nullptr;
    }
    auto set = [&](CFStringRef k, CFTypeRef v) { VTSessionSetProperty(session, k, v); };
    if (!session)
    {
        if (VTCompressionSessionCreate(nullptr, w, h, kCMVideoCodecType_H264, nullptr, nullptr, nullptr, OnEncoded, nullptr, &session) != noErr)
        {
            session = nullptr;
            return false;
        }
        s.w = w; s.h = h; s.bitrate = 0;
        set(kVTCompressionPropertyKey_RealTime, kCFBooleanTrue);
        set(kVTCompressionPropertyKey_AllowFrameReordering, kCFBooleanFalse);
        set(kVTCompressionPropertyKey_ProfileLevel, kVTProfileLevel_H264_ConstrainedBaseline_AutoLevel); // one reference frame, as declared above
        set(kVTCompressionPropertyKey_PrioritizeEncodingSpeedOverQuality, kCFBooleanTrue);
        // Key frames only on demand: periodic ones make still areas pulse.
        set(kVTCompressionPropertyKey_MaxKeyFrameInterval, (__bridge CFTypeRef)@(1 << 30));
        set(kVTCompressionPropertyKey_ExpectedFrameRate, (__bridge CFTypeRef)@(fps));
        set(kVTCompressionPropertyKey_ColorPrimaries, kCVImageBufferColorPrimaries_ITU_R_709_2);
        set(kVTCompressionPropertyKey_TransferFunction, kCVImageBufferTransferFunction_ITU_R_709_2);
        set(kVTCompressionPropertyKey_YCbCrMatrix, kCVImageBufferYCbCrMatrix_ITU_R_709_2);
    }
    if (bitrate != s.bitrate) set(kVTCompressionPropertyKey_AverageBitRate, (__bridge CFTypeRef)@(s.bitrate = bitrate));
    return true;
}

static void Encode(CVPixelBufferRef pixels, const Job& job)
{
    int w = (int)CVPixelBufferGetWidth(pixels), h = (int)CVPixelBufferGetHeight(pixels);
    if (PrepareSession(sessions[job.stream], w, h, job.bitrate, job.fps))
    {
        auto options = job.key ? @{ (__bridge id)kVTEncodeFrameOptionKey_ForceKeyFrame: @YES } : nil;
        auto frame = new Frame { job.time, job.stream };
        if (VTCompressionSessionEncodeFrame(sessions[job.stream].session, pixels, CMTimeMake((int64_t)(job.time * 1000), 1000000), kCMTimeInvalid,
                                            (__bridge CFDictionaryRef)options, frame, nullptr) == noErr) return;
        delete frame;
    }
    encoding[job.stream]--;
}

static bool PreparePool(Pool& p, id<MTLDevice> device, int w, int h)
{
    auto& pool = p.pool;
    if (!cache && CVMetalTextureCacheCreate(nullptr, nullptr, device, nullptr, &cache) != kCVReturnSuccess) return false;
    if (pool && w == p.w && h == p.h) return true;
    if (pool) { CVPixelBufferPoolRelease(pool); pool = nullptr; }
    p.w = w; p.h = h;
    return CVPixelBufferPoolCreate(nullptr, nullptr, (__bridge CFDictionaryRef)@{
        (id)kCVPixelBufferPixelFormatTypeKey: @(kCVPixelFormatType_32BGRA),
        (id)kCVPixelBufferWidthKey: @(w), (id)kCVPixelBufferHeightKey: @(h),
        (id)kCVPixelBufferMetalCompatibilityKey: @YES, (id)kCVPixelBufferIOSurfacePropertiesKey: @{},
    }, &pool) == kCVReturnSuccess;
}

/// Adds the copy to a command buffer; the frame goes to the encoder once the GPU has finished it.
static bool Copy(const Job& job, id<MTLCommandBuffer> commands)
{
    auto source = job.texture;
    int w = (int)source.width & ~1, h = (int)source.height & ~1; // H.264 needs even sizes
    if (!PreparePool(pools[job.stream], source.device, w, h)) return false;
    CVPixelBufferRef pixels = nullptr;
    if (CVPixelBufferPoolCreatePixelBuffer(nullptr, pools[job.stream].pool, &pixels) != kCVReturnSuccess) return false;
    CVMetalTextureRef target = nullptr;
    if (CVMetalTextureCacheCreateTextureFromImage(nullptr, cache, pixels, nullptr, source.pixelFormat, w, h, 0, &target) != kCVReturnSuccess)
    {
        CVPixelBufferRelease(pixels);
        return false;
    }
    auto blit = [commands blitCommandEncoder];
    [blit copyFromTexture:source sourceSlice:0 sourceLevel:0 sourceOrigin:MTLOriginMake(0, 0, 0) sourceSize:MTLSizeMake(w, h, 1)
                toTexture:CVMetalTextureGetTexture(target) destinationSlice:0 destinationLevel:0 destinationOrigin:MTLOriginMake(0, 0, 0)];
    [blit endEncoding];
    Job copy = job;
    copy.texture = nil;
    [commands addCompletedHandler:^(id<MTLCommandBuffer>) {
        CFRelease(target);
        dispatch_async(encodeQueue, ^{ Encode(pixels, copy); CVPixelBufferRelease(pixels); });
    }];
    return true;
}

static void UNITY_INTERFACE_API OnRenderEvent(int)
{
    Job job;
    {
        std::lock_guard<std::mutex> g(lock);
        if (jobs.empty()) return;
        job = jobs.front();
        jobs.pop_front();
    }
    metal->EndCurrentCommandEncoder();
    if (!Copy(job, metal->CurrentCommandBuffer())) { encoding[job.stream]--; return; }
    metal->CommitCurrentCommandBuffer(); // now, instead of whenever Unity next commits
}

// Every frame Unity presents makes macOS recompose the whole screen, even under other windows: half the GPU on a big
// display. There is no setting for it, so presenting itself is intercepted and skipped while nobody is using Unity.
enum { Show, Slow, Hide };
static std::atomic<int> windows { Show };
static IMP presentInBuffer, presentNow;

static bool Skip(id<CAMetalDrawable> drawable)
{
    if (windows == Show) return false;
    if (windows == Hide) return true;
    static std::mutex guard;
    static std::unordered_map<void*, double> last; // per view, so that one busy view does not freeze the others
    std::lock_guard<std::mutex> g(guard);
    double now = CACurrentMediaTime();
    auto& at = last[(__bridge void*)drawable.layer];
    if (now - at < 0.1) return true;
    at = now;
    return false;
}

static void PresentInBuffer(id self, SEL name, id<CAMetalDrawable> drawable)
{
    if (!Skip(drawable)) ((void (*)(id, SEL, id))presentInBuffer)(self, name, drawable);
}

static void PresentNow(id<CAMetalDrawable> self, SEL name)
{
    if (!Skip(self)) ((void (*)(id, SEL))presentNow)(self, name);
}

static void InterceptPresent(id<MTLDevice> device)
{
    auto buffer = class_getInstanceMethod(object_getClass([[device newCommandQueue] commandBuffer]), @selector(presentDrawable:));
    auto layer = [CAMetalLayer layer];
    layer.device = device;
    layer.drawableSize = CGSizeMake(16, 16);
    id sample = [layer nextDrawable];
    auto drawable = sample ? class_getInstanceMethod(object_getClass(sample), @selector(present)) : nullptr;
    if (buffer) presentInBuffer = method_setImplementation(buffer, (IMP)PresentInBuffer);
    if (drawable) presentNow = method_setImplementation(drawable, (IMP)PresentNow);
}

extern "C"
{
    void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces* unity) { metal = unity->Get<IUnityGraphicsMetalV2>(); }
    void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginUnload() { metal = nullptr; }

    /// Render event to issue after each RPV_Queue; null when this Editor has no usable Metal interface.
    UNITY_INTERFACE_EXPORT void* RPV_Event() { return metal ? (void*)OnRenderEvent : nullptr; }

    UNITY_INTERFACE_EXPORT int RPV_Streams() { return StreamCount; }

    /// The texture must be 8-bit BGRA. time and stream (from 0) come back with the encoded frame.
    UNITY_INTERFACE_EXPORT void RPV_Queue(void* texture, double time, int key, int bitrate, int fps, int stream)
    {
        encoding[stream]++;
        std::lock_guard<std::mutex> g(lock);
        jobs.push_back({ (__bridge id<MTLTexture>)texture, time, key != 0, bitrate, fps, stream });
    }

    /// Main thread. While held, covered windows are not presented and visible ones only ten times a second.
    /// Returns how much is held back (0 = nothing); when that drops, the caller must repaint every view.
    UNITY_INTERFACE_EXPORT int RPV_HoldWindows(int hold)
    {
        int wanted = Show;
        if (hold && metal)
        {
            static dispatch_once_t once;
            dispatch_once(&once, ^{ InterceptPresent(metal->MetalDevice()); });
            wanted = Hide;
            for (NSWindow* w in NSApp.windows)
                if (w.visible && (w.occlusionState & NSWindowOcclusionStateVisible)) { wanted = Slow; break; }
        }
        windows = wanted;
        return wanted;
    }

    UNITY_INTERFACE_EXPORT int RPV_Encoding(int stream) { return encoding[stream]; }

    /// Waits for the next frame (Annex B). Returns its size, 0 on timeout, or minus the size when the buffer is too small.
    UNITY_INTERFACE_EXPORT int RPV_Take(uint8_t* buffer, int capacity, int timeoutMs, double* time, int* key, int* stream)
    {
        std::unique_lock<std::mutex> g(lock);
        if (!ready.wait_for(g, std::chrono::milliseconds(timeoutMs), [] { return !packets.empty(); })) return 0;
        auto& p = packets.front();
        int size = (int)p.data.size();
        if (size > capacity) return -size;
        memcpy(buffer, p.data.data(), size);
        *time = p.time;
        *key = p.key;
        *stream = p.stream;
        packets.pop_front();
        return size;
    }
}
