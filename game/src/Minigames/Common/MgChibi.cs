using System;
using Godot;
using PartyElephant.Game.Characters;
using Expression = PartyElephant.Game.Characters.Expression;

namespace PartyElephant.Game.Minigames;

/// <summary>Semantic reactions of an avatar; the views only speak in these (plus the base locomotion clip).</summary>
public enum MgMood { Neutral, Effort, Nervous, Cheer, Shock, Dizzy, Sad, Victory }

/// <summary>
/// ADAPTER for avatars in the minigame scenes: the ONLY class here that touches the character component. It wraps
/// the shared <see cref="AvatarActor"/> (game/src/Characters, ARCHITECTURE §6: facial expressions, gestures, emote
/// stickers). The views call <see cref="Base"/> (looping locomotion: idle, run, glide, fall, hold, wave),
/// <see cref="SetMood"/> (lasting state) and <see cref="React"/> (short reaction driven by a frame event):
/// a mood always sets the face; with <c>body: true</c> it also plays a gesture (effort lean, shock jump, dizzy
/// wobble, slump, cheer, victory dance …). The node itself is a plain Node3D the views move, turn and scale; the
/// model faces +Z.
/// </summary>
public partial class MgChibi : Node3D
{
    public string AvatarId => _actor.AvatarId;
    public bool Loaded => _actor.Loaded;
    public string Current => _actor.Current;
    public bool IsPlaying => _actor.IsPlaying;
    /// <summary>The wrapped component (for attachments and anything not covered here).</summary>
    public AvatarActor Actor => _actor;

    private AvatarActor _actor = null!;
    private string _baseClip = "idle";
    private float _baseSpeed = 1, _reactT, _busy;
    private MgMood _mood, _react;
    private bool _moodBody = true, _dirty = true, _started;
    private Gesture? _shown;
    private double _t;

    /// <param name="emotes">Emote stickers above the head (switch off when 20+ avatars share one screen).</param>
    public static MgChibi Create(string? avatarId, int slot, float outlineMinPixels = 1.2f, int salt = 0, bool emotes = true)
    {
        var c = new MgChibi();
        c._actor = AvatarActor.Create(avatarId, salt);
        c._actor.SetOutline(outlineMinPixels);
        c._actor.ShowEmotes = emotes;
        c._actor.IdleVariety = false;       // the minigame decides what the body does
        c.Name = "Chibi_" + c._actor.AvatarId;
        c.AddChild(c._actor);
        _ = slot;
        return c;
    }

    /// <summary>The mood shown right now (a running reaction wins over the lasting mood).</summary>
    public MgMood Showing => _reactT > 0 ? _react : _mood;

    /// <summary>Looping locomotion under the moods: idle, run, glide, fall, hold, wave.</summary>
    public void Base(string clip, float speed = 1f)
    {
        if (clip != _baseClip) { _baseClip = clip; _dirty = true; }
        _baseSpeed = speed;
        _started = true;
    }

    /// <summary>Lasting mood (until changed): sets the face; with <paramref name="body"/> also a looping gesture
    /// (Victory dance, Sad slump, Effort lean, Nervous fidget) instead of the base clip.</summary>
    public void SetMood(MgMood mood, bool body = true)
    {
        if (mood == _mood && body == _moodBody) return;
        _mood = mood; _moodBody = body; _dirty = true; _started = true;
        _actor.SetExpression(Face(mood));
    }

    /// <summary>Short reaction (frame event): face for <paramref name="seconds"/>; with <paramref name="body"/> a one-shot gesture.</summary>
    public void React(MgMood mood, float seconds, bool body = true)
    {
        _react = mood; _reactT = seconds; _started = true;
        _actor.SetExpression(Face(mood), Mathf.Max(0.3f, seconds));
        if (!body) return;
        Gesture g = mood switch
        {
            MgMood.Cheer => (GetInstanceId() & 1) == 0 ? Gesture.Cheer : Gesture.FistPump,
            MgMood.Victory => Gesture.FistPump,
            MgMood.Shock => Gesture.ShockJump,
            MgMood.Dizzy => Gesture.DizzyWobble,
            MgMood.Sad => Gesture.Slump,
            MgMood.Effort => Gesture.EffortLean,
            MgMood.Nervous => Gesture.Fidget,
            _ => Gesture.Idle,
        };
        if (g == Gesture.Idle) return;
        _actor.SpeedScale = 1;
        _actor.PlayGesture(g);          // once, then the actor returns to its ambient clip
        _busy = Mathf.Max(seconds, 0.9f);
    }

    /// <summary>Round finale for a winner: victory dance; a scorner (<paramref name="scorn"/>) first taunts with a smug face.</summary>
    public void Celebrate(bool scorn)
    {
        SetMood(MgMood.Victory);
        if (!scorn) return;
        _actor.SetExpression(Expression.Smug, 2.2f);
        _actor.SpeedScale = 1;
        _actor.PlayGesture(Gesture.Taunt);
        _busy = 2.0f;
    }

    /// <summary>Round finale for a loser near the winners: cries or holds their head, then slumps in sorrow.</summary>
    public void Grieve(bool cry)
    {
        SetMood(MgMood.Sad);
        _actor.SetExpression(cry ? Expression.Crying : Expression.Disappointed, 2.6f);
        _actor.SpeedScale = 1;
        _actor.PlayGesture(cry ? Gesture.Cry : Gesture.HeadInHands);
        _busy = 2.2f;
    }

    private static Expression Face(MgMood m) => m switch
    {
        MgMood.Effort => Expression.Effort,
        MgMood.Nervous => Expression.Nervous,
        MgMood.Cheer => Expression.Happy,
        MgMood.Shock => Expression.Surprised,
        MgMood.Dizzy => Expression.Dizzy,
        MgMood.Sad => Expression.Disappointed,
        MgMood.Victory => Expression.Cheering,
        _ => Expression.Neutral,
    };

    private static Gesture ClipGesture(string clip) => clip switch
    {
        "run" => Gesture.Run, "jump" => Gesture.Jump, "fall" => Gesture.Fall, "hit" => Gesture.Hit, "glide" => Gesture.Glide,
        "hold" => Gesture.Hold, "win" => Gesture.Win, "lose" => Gesture.Lose, "wave" => Gesture.Wave, _ => Gesture.Idle,
    };

    public override void _Process(double delta)
    {
        if (!_started) return;
        _t += delta;
        if (_reactT > 0) _reactT -= (float)delta;
        if (_busy > 0) { _busy -= (float)delta; if (_busy > 0) return; _dirty = true; }

        // the looping clip under everything: a body mood replaces the base locomotion
        Gesture want = ClipGesture(_baseClip);
        float speed = _baseSpeed;
        if (_moodBody)
            switch (_mood)
            {
                case MgMood.Victory: want = Gesture.VictoryDance; speed = 1; break;
                case MgMood.Sad: want = Gesture.Slump; speed = 1; break;
                case MgMood.Effort: want = Gesture.EffortLean; speed = 1; break;
                case MgMood.Nervous: want = Gesture.Fidget; speed = 1.2f; break;
            }
        else if (_mood == MgMood.Effort) speed *= 1.25f;
        else if (_mood == MgMood.Nervous) speed *= 1.4f;
        if (_dirty || _shown != want)
        {
            _dirty = false;
            _shown = want;
            _actor.PlayGesture(want, loop: true);
        }
        if (!Mathf.IsEqualApprox(_actor.SpeedScale, speed)) _actor.SpeedScale = speed;
        // a small shiver for "nervous" that also reads when the avatar is tiny
        _actor.Position = Showing == MgMood.Nervous ? new Vector3(Mathf.Sin((float)_t * 47f) * 0.014f, 0, 0) : Vector3.Zero;
    }

    /// <summary>Direct clip access (set-up poses); prefer <see cref="Base"/>.</summary>
    public void Play(string clip, float speed = 1f, float blend = 0.15f, bool restart = false) => _actor.Play(clip, speed, blend, restart);

    /// <summary>Random phase so 36 characters do not move in sync.</summary>
    public void Desync(float seed) => _actor.Desync(seed % 1f);

    /// <summary>White rim 0..1 (invulnerability blink).</summary>
    public void SetRim(float v) => _actor.SetRim(v);

    /// <summary>Flat colour mixed over the character (hit flash).</summary>
    public void SetTint(Color c, float amount) => _actor.SetTint(c, amount);

    public void SetOutline(float minPixels, float width = 0.0065f) => _actor.SetOutline(minPixels, width);

    /// <summary>Turns the node so the model's front (+Z) points along <paramref name="dir"/> (XZ).</summary>
    public void FaceTo(Vector3 dir, float lerp = 1f)
    {
        if (dir.X * dir.X + dir.Z * dir.Z < 1e-6f) return;
        float yaw = Mathf.Atan2(dir.X, dir.Z);
        Rotation = new Vector3(Rotation.X, Mathf.LerpAngle(Rotation.Y, yaw, lerp), Rotation.Z);
    }
}
