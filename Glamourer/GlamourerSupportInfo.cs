using Glamourer.Automation;
using Glamourer.Config;
using Glamourer.Designs;
using Glamourer.Services;
using Glamourer.State;
using ImSharp;
using Luna;
using Penumbra.GameData.Actors;
using Penumbra.GameData.Interop;

namespace Glamourer;

public sealed class GlamourerSupportInfo(IPluginLoader mainLoader, MessageService messager)
    : SupportInfoProvider(mainLoader, messager), ISingletonService
{
    protected override void PrepareData(IReadOnlySet<CallerPlugin>? callers)
    {
        base.PrepareData(callers);
        if (!PluginLoader.HasPlugin)
            return;

        AddSettings();
        AddStatistics();
    }

    private void AddSettings()
    {
        var config = PluginLoader.Services.GetService<Configuration>();
        var cheats = PluginLoader.Services.GetService<CodeService>();
        StartSection("Settings", 1000);
        AddProperty("Enable Auto Designs",        config.EnableAutoDesigns);
        AddProperty("Gear Protection",            config.UseRestrictedGearProtection);
        AddProperty("Item Restriction",           config.UnlockedItemMode);
        AddProperty("Revert on Zone Change",      config.RevertManualChangesOnZoneChange);
        AddProperty("Keep Manual Changes",        config.RespectManualOnAutomationUpdate);
        AddProperty("Auto-Reload Gear",           config.AutoRedrawEquipOnChanges);
        AddProperty("Apply Associated Mods",      config.AlwaysApplyAssociatedMods);
        AddProperty("Use Temporary Mod Settings", config.UseTemporarySettings);
        AddProperty("Apply Entire Weapon",        config.ChangeEntireItem);
        AddProperty("Smaller Equip Display",      config.SmallEquip);
        AddProperty("Show QDB",                   config.Ephemeral.ShowDesignQuickBar);
        AddPropertyIfNot("QDB Hotkey",    config.ToggleQuickDesignBar, default);
        AddPropertyIfNot("Hidden Panels", config.HideDesignPanel,      default);
        AddProperty("Debug Mode",           config.DebugMode);
        AddProperty("Festival Easter Eggs", $"{config.FestivalMode} ({config.LastFestivalPopup:d})");
        if (cheats.AllEnabled is not 0)
            AddProperty("Cheat Codes", $"{(ulong)cheats.AllEnabled:X8}");
    }

    private void AddStatistics()
    {
        var designManager = PluginLoader.Services.GetService<DesignManager>();
        var autoManager   = PluginLoader.Services.GetService<AutoDesignManager>();
        var stateManager  = PluginLoader.Services.GetService<StateManager>();
        var objectManager = PluginLoader.Services.GetService<ActorObjectManager>();
        var currentPlayer = objectManager.PlayerData.Identifier;
        var states        = stateManager.Where(kvp => objectManager.ContainsKey(kvp.Key)).ToList();

        StartSection("Statistics", 100);
        AddProperty("Current Player",  currentPlayer.IsValid ? currentPlayer.Incognito(null) : "None");
        AddProperty("Saved Designs",   designManager.Designs.Count);
        AddProperty("Automation Sets", $"{autoManager.Count} ({autoManager.Count(set => set.Enabled)} Enabled)");
        AddProperty("Actor States",    $"{stateManager.Count} ({states.Count} Visible, {stateManager.Values.Count(s => s.IsLocked)} Locked)");

        AddAutomation(autoManager);
        AddStates(states);
    }

    private void AddAutomation(AutoDesignManager autoManager)
    {
        var enabledAutomation = autoManager.Where(s => s.Enabled).ToList();
        if (enabledAutomation.Count is 0)
            return;

        StartSection("Enabled Automation", 100);
        foreach (var set in enabledAutomation)
        {
            AddProperty(set.Identifiers.First().Incognito(null),
                $"{(set.Name.Length >= 2 ? $"{set.Name.AsSpan(0, 2)}..." : set.Name)} ({set.Designs.Count} {(set.Designs.Count is 1 ? "Design" : "Designs")})",
                false);
        }
    }

    private void AddStates(List<KeyValuePair<ActorIdentifier, ActorState>> states)
    {
        if (states.Count is 0)
            return;

        StartSection("State", 20);
        foreach (var (ident, state) in states)
        {
            var sources = StateSource.Values.Select(s => (0, s)).ToArray();
            foreach (var source in StateIndex.All.Select(s => state.Sources[s]))
                ++sources[(int)source].Item1;
            foreach (var material in state.Materials.Values)
                ++sources[(int)material.Value.Source].Item1;
            var sourcesString = string.Join(", ", sources.Where(s => s.Item1 > 0).Select(s => $"{s.s} {s.Item1}"));
            AddProperty(ident.Incognito(null),
                $"{(state.IsLocked ? "Locked, " : string.Empty)}Job {state.LastJob.Id}, Zone {state.LastTerritory}, Materials {state.Materials.Values.Count}, {sourcesString}",
                false);
        }
    }
}
