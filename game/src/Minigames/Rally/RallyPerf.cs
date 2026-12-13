using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// <c>--rally-perf</c>: every two seconds the log gets the rendering cost of the race on the TV: draw calls, primitives, objects, the frame
/// time the engine measured on the CPU and on the GPU (the window is vsync capped, so the frame rate alone says nothing), and the
/// average and worst delta. The numbers quoted in docs/RALLY.md come from this line.
/// </summary>
public sealed class RallyPerf
{
    private readonly Viewport _vp;
    private double _acc, _sum, _max;
    private int _n;

    public RallyPerf(Viewport vp)
    {
        _vp = vp;
        RenderingServer.ViewportSetMeasureRenderTime(vp.GetViewportRid(), true);
    }

    public void Tick(double dt)
    {
        _acc += dt; _sum += dt; _n++; if (dt > _max) _max = dt;
        if (_acc < 2.0) return;
        var rid = _vp.GetViewportRid();
        double cpu = RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid), gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        long draws = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        long prims = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
        long objs = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame);
        double proc = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;
        Log.Info("rally", $"perf: draws {draws}, primitives {prims / 1000.0:0}k, objects {objs}, render cpu {cpu:0.00} ms, gpu {gpu:0.00} ms, process {proc:0.00} ms, frame avg {_sum / _n * 1000:0.0} ms (max {_max * 1000:0.0}), {_n / _acc:0} fps");
        _acc = _sum = _max = 0; _n = 0;
    }
}
