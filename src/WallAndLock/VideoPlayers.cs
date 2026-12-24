// WallAndLock - the two video players: VLC (first choice) and Windows' own.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

// A video player in a window: VLC when it is installed (plays every type, iPhone videos too), otherwise
// Windows' own video engine.
public interface IVideoPlayer : IDisposable
{
    string Current { get; }
    string Name { get; }
    void Play(string path);
    void Pause();
    void Resume();
    void Restart();
    void SetVolume(int volume);   // 0-100, while playing
    bool Showing { get; }         // the first image is there
    bool Ended { get; }
    bool Failed { get; }
}

public static class VideoPlayers
{
    public static IVideoPlayer Create(IntPtr window, int volume) { return Create(window, volume, false); }

    // For the desktop: never any sound.
    public static IVideoPlayer CreateSilent(IntPtr window) { return Create(window, 0, true); }

    static IVideoPlayer Create(IntPtr window, int volume, bool desktop)
    {
        if (VlcFolder.Find() != null)
        {
            try { return new VlcPlayer(window, volume, desktop); }
            catch { }   // VLC could not be started (e.g. a 32-bit VLC): Windows' own player
        }
        return new VideoPlayer(window, volume);
    }

}

// Plays videos with VLC's engine (libvlc.dll in VLC's folder; VLC is free and open source, videolan.org).
public sealed class VlcPlayer : IVideoPlayer
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool SetDllDirectory(string path);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr libvlc_new(int argc, string[] argv);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr libvlc_media_new_path(IntPtr inst, byte[] utf8Path);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern void libvlc_media_release(IntPtr media);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr libvlc_media_player_new(IntPtr inst);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern void libvlc_media_player_release(IntPtr mp);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern void libvlc_media_player_set_media(IntPtr mp, IntPtr media);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern void libvlc_media_player_set_hwnd(IntPtr mp, IntPtr hwnd);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern int libvlc_media_player_play(IntPtr mp);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern void libvlc_media_player_set_pause(IntPtr mp, int pause);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern void libvlc_media_player_stop(IntPtr mp);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern int libvlc_media_player_get_state(IntPtr mp);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern int libvlc_audio_set_volume(IntPtr mp, int volume);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern void libvlc_audio_set_mute(IntPtr mp, int mute);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern void libvlc_video_set_mouse_input(IntPtr mp, uint on);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern uint libvlc_media_player_has_vout(IntPtr mp);
    [DllImport("libvlc.dll", CallingConvention = CallingConvention.Cdecl)] static extern void libvlc_video_set_key_input(IntPtr mp, uint on);

    static IntPtr inst;
    IntPtr mp;
    int volume;
    bool volumeSet;
    public string Current { get; private set; }
    public string Name { get { return "VLC"; } }

    public VlcPlayer(IntPtr window, int volume, bool desktop)
    {
        this.volume = Math.Max(0, Math.Min(100, volume));
        if (inst == IntPtr.Zero)
        {
            string d = VlcFolder.Find();
            SetDllDirectory(d);
            Environment.SetEnvironmentVariable("VLC_PLUGIN_PATH", Path.Combine(d, "plugins"));
            var options = new List<string> { "--no-video-title-show", "--no-osd", "--quiet", "--no-sub-autodetect-file", "--no-snapshot-preview", "--no-stats",
                // VLC otherwise runs small scripts from the user's folder, where any program could put one. Its own settings file
                // (also in that folder) is not read either.
                "--no-lua", "--ignore-config" };
            // On the desktop: no sound at all, and the screen may still switch off by itself while a video plays.
            if (desktop) options.AddRange(new[] { "--no-audio", "--no-disable-screensaver" });
            inst = libvlc_new(options.Count, options.ToArray());
            if (inst == IntPtr.Zero) throw new Exception("VLC could not start");
        }
        mp = libvlc_media_player_new(inst);
        if (mp == IntPtr.Zero) throw new Exception("VLC player could not start");
        libvlc_media_player_set_hwnd(mp, window);
        libvlc_video_set_mouse_input(mp, 0);   // keys and clicks stay with Windows (the PIN box)
        libvlc_video_set_key_input(mp, 0);
    }

    public void Play(string path)
    {
        Current = path;
        IntPtr m = libvlc_media_new_path(inst, Encoding.UTF8.GetBytes(path + "\0"));
        if (m == IntPtr.Zero) throw new Exception("VLC could not open " + Path.GetFileName(path));
        libvlc_media_player_set_media(mp, m);
        libvlc_media_release(m);
        volumeSet = false;
        if (libvlc_media_player_play(mp) != 0) throw new Exception("VLC could not play " + Path.GetFileName(path));
    }

    int State()
    {
        int s = libvlc_media_player_get_state(mp);
        if (s == 3 && !volumeSet)   // playing: the sound level can be set now
        {
            libvlc_audio_set_volume(mp, volume);
            libvlc_audio_set_mute(mp, volume <= 0 ? 1 : 0);
            volumeSet = true;
        }
        return s;
    }

    public void SetVolume(int v)
    {
        volume = Math.Max(0, Math.Min(100, v));
        try { libvlc_audio_set_volume(mp, volume); libvlc_audio_set_mute(mp, volume <= 0 ? 1 : 0); } catch { }
    }
    public void Pause() { try { libvlc_media_player_set_pause(mp, 1); } catch { } }
    public void Resume() { try { libvlc_media_player_set_pause(mp, 0); } catch { } }
    public void Restart() { Play(Current); }   // opening the file again keeps the picture on screen; stop would show black
    public bool Showing { get { try { return State() >= 3 && libvlc_media_player_has_vout(mp) > 0; } catch { return false; } } }
    public bool Ended { get { try { int s = State(); return s == 6 || s == 5; } catch { return true; } } }   // ended (or stopped)
    public bool Failed { get { try { return State() == 7; } catch { return true; } } }

    public void Dispose()
    {
        if (mp == IntPtr.Zero) return;
        try { libvlc_media_player_stop(mp); libvlc_media_player_release(mp); } catch { }
        mp = IntPtr.Zero;
    }
}

// Plays one video full-window with Windows' own video engine (Media Foundation, part of Windows; nothing extra
// is installed). The video keeps its shape; black bars fill the rest.
public sealed class VideoPlayer : IVideoPlayer
{
    public string Name { get { return "Windows"; } }

    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        // Only SetUINT32, SetUINT64 and SetUnknown are used; the others keep the order of the real interface.
        void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64();
        void GetDouble(); void GetGUID(); void GetStringLength(); void GetString(); void GetAllocatedString();
        void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown(); void SetItem(); void DeleteItem();
        void DeleteAllItems();
        void SetUINT32(ref Guid key, int value);
        void SetUINT64(ref Guid key, long value);
        void SetDouble(); void SetGUID(); void SetString(); void SetBlob();
        void SetUnknown(ref Guid key, [MarshalAs(UnmanagedType.IUnknown)] object value);
    }

    [ComImport, Guid("98a1b0bb-03eb-4935-ae7c-93c1fa0e1c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaEngine
    {
        [PreserveSig] int GetError(out IntPtr error);
        void SetErrorCode(int code);
        void SetSourceElements(IntPtr elements);
        void SetSource([MarshalAs(UnmanagedType.BStr)] string url);
        void GetCurrentSource(out IntPtr url);
        [PreserveSig] ushort GetNetworkState();
        [PreserveSig] int GetPreload();
        void SetPreload(int preload);
        void GetBuffered(out IntPtr ranges);
        void Load();
        void CanPlayType([MarshalAs(UnmanagedType.BStr)] string type, out int answer);
        [PreserveSig] ushort GetReadyState();
        [PreserveSig] bool IsSeeking();
        [PreserveSig] double GetCurrentTime();
        void SetCurrentTime(double seconds);
        [PreserveSig] double GetStartTime();
        [PreserveSig] double GetDuration();
        [PreserveSig] bool IsPaused();
        [PreserveSig] double GetDefaultPlaybackRate();
        void SetDefaultPlaybackRate(double rate);
        [PreserveSig] double GetPlaybackRate();
        void SetPlaybackRate(double rate);
        void GetPlayed(out IntPtr ranges);
        void GetSeekable(out IntPtr ranges);
        [PreserveSig] bool IsEnded();
        [PreserveSig] bool GetAutoPlay();
        void SetAutoPlay(bool autoPlay);
        [PreserveSig] bool GetLoop();
        void SetLoop(bool loop);
        void Play();
        void Pause();
        [PreserveSig] bool GetMuted();
        void SetMuted(bool muted);
        [PreserveSig] double GetVolume();
        void SetVolume(double volume);
        [PreserveSig] bool HasVideo();
        [PreserveSig] bool HasAudio();
        void GetNativeVideoSize(out int x, out int y);
        void GetVideoAspectRatio(out int x, out int y);
        void Shutdown();
    }

    [ComImport, Guid("4D645ACE-26AA-4688-9BE1-DF3516990B93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaEngineClassFactory
    {
        void CreateInstance(int flags, IMFAttributes attributes, out IMFMediaEngine engine);
    }

    [ComImport, Guid("B44392DA-499B-446b-A4CB-005FEAD0E6D5")] class MFMediaEngineClassFactory { }

    // The engine reports events through this; the player checks its state on a timer instead, so they are ignored.
    [ComVisible(true), Guid("fee7c112-e776-42b5-9bbf-0048524e2bd5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFMediaEngineNotify { [PreserveSig] int EventNotify(int ev, IntPtr param1, int param2); }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class Notify : IMFMediaEngineNotify { public int EventNotify(int ev, IntPtr p1, int p2) { return 0; } }

    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IMFAttributes attributes, int size);

    static bool started;
    IMFMediaEngine engine;
    readonly Notify notify = new Notify();   // kept alive as long as the engine
    public string Current { get; private set; }   // the video file being played

    public VideoPlayer(IntPtr window, int volume)
    {
        if (!started) { Marshal.ThrowExceptionForHR(MFStartup(0x20070, 0)); started = true; }
        IMFAttributes a;
        Marshal.ThrowExceptionForHR(MFCreateAttributes(out a, 3));
        Guid callback = new Guid("c60381b8-83a4-41f8-a3d0-de05076849a9");      // MF_MEDIA_ENGINE_CALLBACK
        Guid hwnd = new Guid("d988879b-67c9-4d92-baa7-6eadd446039d");          // MF_MEDIA_ENGINE_PLAYBACK_HWND
        Guid format = new Guid("5066893c-8cf9-42bc-8b8a-472212e52726");        // MF_MEDIA_ENGINE_VIDEO_OUTPUT_FORMAT
        a.SetUnknown(ref callback, notify);
        a.SetUINT64(ref hwnd, window.ToInt64());
        a.SetUINT32(ref format, 87);                                           // DXGI_FORMAT_B8G8R8A8_UNORM
        var factory = (IMFMediaEngineClassFactory)new MFMediaEngineClassFactory();
        factory.CreateInstance(0, a, out engine);
        engine.SetVolume(Math.Max(0, Math.Min(100, volume)) / 100.0);
        engine.SetMuted(volume <= 0);
    }

    public void Play(string path)
    {
        Current = path;
        engine.SetSource(new Uri(path).AbsoluteUri);
        engine.Play();
    }

    public void SetVolume(int v)
    {
        try { engine.SetVolume(Math.Max(0, Math.Min(100, v)) / 100.0); engine.SetMuted(v <= 0); } catch { }
    }
    public void Pause() { try { engine.Pause(); } catch { } }
    public void Resume() { try { engine.Play(); } catch { } }
    public void Restart() { try { engine.SetCurrentTime(0); engine.Play(); } catch { } }
    public bool Ended { get { try { return engine.IsEnded(); } catch { return true; } } }
    public bool Showing { get { try { return engine.HasVideo() && engine.GetCurrentTime() > 0; } catch { return false; } } }

    // True when the video could not be played (e.g. a format Windows can't show).
    public bool Failed
    {
        get
        {
            try
            {
                IntPtr e; engine.GetError(out e);
                if (e == IntPtr.Zero) return false;
                Marshal.Release(e);
                return true;
            }
            catch { return true; }
        }
    }

    public void Dispose()
    {
        if (engine == null) return;
        try { engine.Shutdown(); } catch { }
        try { Marshal.ReleaseComObject(engine); } catch { }
        engine = null;
    }
}
