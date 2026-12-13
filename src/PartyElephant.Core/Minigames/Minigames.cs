using System.Runtime.CompilerServices;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>
/// Registers the four built-in simulations (and Jingle Rally, which is not in the menu order yet) with <see cref="MinigameRegistry"/>.
/// From code inside a PartyElephant.Core.* namespace the name "Minigames" resolves to the namespace, so call it as
/// <c>PartyElephant.Core.Minigames.Minigames.RegisterAll()</c> there; elsewhere <c>Minigames.RegisterAll()</c> with
/// <c>using PartyElephant.Core.Minigames;</c>. It also runs automatically when the Core assembly loads.
/// </summary>
public static class Minigames
{
    public static void RegisterAll()
    {
        MinigameRegistry.Register(SizzleCube.Id, () => new SizzleCube());
        MinigameRegistry.Register(GlideAcademy.Id, () => new GlideAcademy());
        MinigameRegistry.Register(TrapdoorTwirl.Id, () => new TrapdoorTwirl());
        MinigameRegistry.Register(BumperBash.Id, () => new BumperBash());
        MinigameRegistry.Register(JingleRally.Id, () => new JingleRally());
        MinigameRegistry.Register(JinglePop.Id, () => new JinglePop());
    }

#pragma warning disable CA2255 // intentional: registry must be populated before anyone calls MinigameRegistry.Create
    [ModuleInitializer]
    internal static void AutoRegister() => RegisterAll();
#pragma warning restore CA2255
}
