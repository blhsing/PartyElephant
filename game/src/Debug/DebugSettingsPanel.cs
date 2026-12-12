using System;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Every host setting as plain buttons (used by the debug lobby and the debug host menu).</summary>
public partial class DebugSettingsPanel : VBoxContainer
{
    public void Fill(SessionView s)
    {
        Clear(this);
        AddThemeConstantOverride("separation", 6);
        var st = s.Settings;
        var c = GameClient.Instance;
        void Change(Func<GameSettings, GameSettings> edit) => c.ChangeSettings(edit);

        AddChild(Label(T("Settings", "設定"), 28, Accent));

        var rounds = HBox();
        rounds.AddChild(Label(T($"Rounds: {st.Rounds}", $"回合數：{st.Rounds}")));
        rounds.AddChild(Button("−", () => Change(x => x with { Rounds = Math.Max(1, x.Rounds - 1) })));
        rounds.AddChild(Button("+", () => Change(x => x with { Rounds = Math.Min(GameSettings.MaxRounds, x.Rounds + 1) })));
        AddChild(rounds);

        var games = HBox(6);
        games.AddChild(Label(T("Minigames:", "小遊戲：")));
        foreach (var id in MinigameRegistry.Menu(true))
        {
            bool on = st.Minigames.Contains(id);
            string gid = id;
            var b = Button((on ? "■ " : "□ ") + id, () => Change(x =>
            {
                var set = x.Minigames.ToList();
                if (set.Contains(gid)) { if (set.Count > 1) set.Remove(gid); } else set.Add(gid);
                return x with { Minigames = set.ToArray() };
            }));
            games.AddChild(b);
        }
        AddChild(games);

        var tl = HBox();
        string limit = st.TimeLimitMinutes is { } m ? T($"{m} min", $"{m} 分鐘") : T("none", "無");
        tl.AddChild(Label(T($"Time limit: {limit}", $"時間限制：{limit}")));
        tl.AddChild(Button(T("change", "變更"), () => Change(x => x with
        {
            TimeLimitMinutes = x.TimeLimitMinutes switch { null => 10, 10 => 20, 20 => 30, 30 => 60, _ => null },
        })));
        tl.AddChild(Button(st.TimeLimitMode == TimeLimitMode.Abort ? T("abort current game", "中止目前遊戲") : T("let it finish", "讓它完成"),
            () => Change(x => x with { TimeLimitMode = x.TimeLimitMode == TimeLimitMode.Abort ? TimeLimitMode.Finish : TimeLimitMode.Abort })));
        AddChild(tl);

        var we = HBox();
        we.AddChild(Button(T($"White elephant: {(st.WhiteElephant ? "on" : "off")}", $"交換禮物：{(st.WhiteElephant ? "開" : "關")}"),
            () => Change(x => x with { WhiteElephant = !x.WhiteElephant })));
        we.AddChild(Label(T($"Steal limit {st.StealLimit}", $"搶奪上限 {st.StealLimit}")));
        we.AddChild(Button("−", () => Change(x => x with { StealLimit = Math.Max(0, x.StealLimit - 1) })));
        we.AddChild(Button("+", () => Change(x => x with { StealLimit = Math.Min(GameSettings.MaxStealLimit, x.StealLimit + 1) })));
        we.AddChild(Button(st.StealLimitScope == StealLimitScope.PerOwner ? T("per owner", "每位持有者") : T("per gift", "每份禮物"),
            () => Change(x => x with { StealLimitScope = x.StealLimitScope == StealLimitScope.PerOwner ? StealLimitScope.PerGift : StealLimitScope.PerOwner })));
        AddChild(we);

        var audio = HBox();
        audio.AddChild(Button(T($"Music {(st.MusicOn ? "on" : "off")}", $"音樂 {(st.MusicOn ? "開" : "關")}"), () => Change(x => x with { MusicOn = !x.MusicOn })));
        audio.AddChild(Label($"{st.MusicVolume * 100:0}%"));
        audio.AddChild(Button("−", () => Change(x => x with { MusicVolume = Math.Max(0, Math.Round(x.MusicVolume - 0.1, 1)) })));
        audio.AddChild(Button("+", () => Change(x => x with { MusicVolume = Math.Min(1, Math.Round(x.MusicVolume + 0.1, 1)) })));
        audio.AddChild(Button(T($"Sound {(st.SfxOn ? "on" : "off")}", $"音效 {(st.SfxOn ? "開" : "關")}"), () => Change(x => x with { SfxOn = !x.SfxOn })));
        audio.AddChild(Label($"{st.SfxVolume * 100:0}%"));
        audio.AddChild(Button("−", () => Change(x => x with { SfxVolume = Math.Max(0, Math.Round(x.SfxVolume - 0.1, 1)) })));
        audio.AddChild(Button("+", () => Change(x => x with { SfxVolume = Math.Min(1, Math.Round(x.SfxVolume + 0.1, 1)) })));
        AddChild(audio);

        var lang = HBox();
        lang.AddChild(Button(st.Language == I18n.En ? "Language: English" : "語言：繁體中文", () => I18n.SetLanguage(I18n.IsZh ? I18n.En : I18n.ZhTw)));
        lang.AddChild(Button(T("Reset to defaults", "恢復預設值"), () => c.ResetSettings()));
        AddChild(lang);

        AddChild(Label(T($"Hotspot: {st.HotspotName} / {st.HotspotPassword}   Room: {st.RoomCode}",
                         $"熱點：{st.HotspotName} / {st.HotspotPassword}   房間碼：{st.RoomCode}"), 22, Dim));
    }
}
