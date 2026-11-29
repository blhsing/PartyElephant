using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// PrtSc → the TV picture on the clipboard as a bitmap (PLAN §7), with a short white flash and a shutter sound.
/// Hooks for designers: <see cref="ShutterSfx"/> (audio id, null = silent), <see cref="ShowFlash"/>, and the
/// <see cref="Taken"/> event (raised on the main thread after the frame was grabbed). Also saves PNG files for the
/// test harness (<c>--shot</c>, autoplay).
/// </summary>
public partial class Screenshot : Node
{
    public static Screenshot Instance { get; private set; } = null!;

    public static string? ShutterSfx { get; set; } = "camera_shutter";
    public static bool ShowFlash { get; set; } = true;
    /// <summary>Raised when PrtSc grabbed a frame (true) or failed (false).</summary>
    public static event Action<bool>? Taken;

    private ColorRect _flash = null!;
    private readonly ConcurrentQueue<(string path, bool ok, string err)> _saved = new();
    private readonly List<Task> _tasks = new();

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        var layer = new CanvasLayer { Layer = 100, Name = "FlashLayer" };
        AddChild(layer);
        _flash = new ColorRect { Color = new Color(1, 1, 1, 0), MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _flash.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_flash);
    }

    public override void _Process(double delta)
    {
        if (WinKeys.ConsumeScreenshotRequest()) CopyToClipboard(prtsc: true);
        while (ScreenClipboard.Done.TryDequeue(out var c))
        {
            if (c.ok)
            {
                Log.Info("shot", $"screenshot copied to the clipboard ({c.w}x{c.h})");
                Notify.Show(I18n.T("toast.screenshotCopied", I18n.Pick("Picture copied to the clipboard", "畫面已複製到剪貼簿")), NotifyKind.Success);
            }
            else
            {
                Log.Warn("shot", $"screenshot not copied: {c.err}");
                Notify.Show(I18n.T("toast.screenshotFailed", I18n.Pick("Could not copy the picture", "無法複製畫面")), NotifyKind.Error);
            }
        }
        while (_saved.TryDequeue(out var r))
        {
            if (r.ok) Log.Info("shot", $"saved {r.path}");
            else Log.Error("shot", $"not saved: {r.path} ({r.err})");
        }
    }

    /// <summary>Copies the current frame to the clipboard. <paramref name="prtsc"/>: written 350 ms later so it wins over Windows' own copy.</summary>
    public void CopyToClipboard(bool prtsc)
    {
        bool ok = false;
        try
        {
            var img = GetViewport().GetTexture()?.GetImage();
            IntPtr owner = (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
            ok = img is not null && !img.IsEmpty() && ScreenClipboard.CopyLater(img, owner, prtsc ? 350 : 0);
            if (!ok) Log.Warn("shot", "no frame for the clipboard");
        }
        catch (Exception e) { Log.Error("shot", "clipboard screenshot failed", e); }
        if (ok)
        {
            if (ShutterSfx is { } id) AudioService.Sfx(id);
            if (ShowFlash) Flash();
        }
        Taken?.Invoke(ok);
    }

    private void Flash()
    {
        _flash.Visible = true;
        _flash.Color = new Color(1, 1, 1, 0.75f);
        var tw = CreateTween();
        tw.TweenProperty(_flash, "color:a", 0f, 0.35);
        tw.TweenCallback(Callable.From(() => _flash.Visible = false));
    }

    /// <summary>Saves the current frame as PNG (off the main thread). Used by the harness and autoplay.</summary>
    public void SaveTo(string path)
    {
        try
        {
            path = Path.GetFullPath(path);
            var img = GetViewport().GetTexture()?.GetImage();
            if (img is null || img.IsEmpty()) { Log.Warn("shot", $"no frame for {path}"); return; }
            if (Path.GetDirectoryName(path) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
            _tasks.RemoveAll(t => t.IsCompleted);
            _tasks.Add(Task.Run(() =>
            {
                try
                {
                    var err = img.SavePng(path);
                    _saved.Enqueue((path, err == Error.Ok, err.ToString()));
                }
                catch (Exception e) { _saved.Enqueue((path, false, e.Message)); }
            }));
        }
        catch (Exception e) { Log.Error("shot", $"screenshot to {path} failed", e); }
    }

    /// <summary>Waits for pending PNG writes (called before quitting).</summary>
    public void Flush()
    {
        try { Task.WaitAll(_tasks.ToArray(), 5000); } catch { }
        while (_saved.TryDequeue(out var r)) Log.Info("shot", r.ok ? $"saved {r.path}" : $"not saved: {r.path} ({r.err})");
    }
}
