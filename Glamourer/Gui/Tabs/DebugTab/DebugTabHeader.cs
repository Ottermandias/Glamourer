using Glamourer.Gui.Tabs.DebugTab.IpcTester;
using ImSharp;
using Luna;
using Penumbra.GameData.Gui.Debug;

namespace Glamourer.Gui.Tabs.DebugTab;

public class DebugTabHeader(ReadOnlySpan<byte> label, params IGameDataDrawer[] subTrees)
{
    public StringU8                       Label    { get; } = new(label);
    public IReadOnlyList<IGameDataDrawer> SubTrees { get; } = subTrees;

    public void Draw()
    {
        using var h = Im.Tree.HeaderId(Label);
        if (!h)
            return;

        foreach (var subTree in SubTrees)
        {
            var       disabled = Im.Disabled(subTree.Disabled);
            using var tree     = Im.Tree.Node(subTree.Label);
            if (tree)
            {
                disabled.Dispose();
                subTree.Draw();
            }
        }
    }

    public static DebugTabHeader CreateInterop(ServiceManager provider)
        => new
        (
            "Interop"u8,
            provider.GetService<ModelEvaluationPanel>(),
            provider.GetService<ObjectManagerPanel>(),
            provider.GetService<PenumbraPanel>(),
            provider.GetService<DynamisPanel>(),
            provider.GetService<IpcTesterPanel>(),
            provider.GetService<DatFilePanel>(),
            provider.GetService<GlamourPlatePanel>(),
            provider.GetService<AdvancedCustomizationDrawer>()
        );

    public static DebugTabHeader CreateGameData(ServiceManager provider)
        => new
        (
            "Game Data"u8,
            provider.GetService<DataServiceDiagnosticsDrawer>(),
            provider.GetService<IdentificationDrawer>(),
            provider.GetService<RestrictedGearDrawer>(),
            provider.GetService<ActorDataDrawer>(),
            provider.GetService<ItemDataDrawer>(),
            provider.GetService<DictStainDrawer>(),
            provider.GetService<CustomizationServicePanel>(),
            provider.GetService<DictJobDrawer>(),
            provider.GetService<DictJobGroupDrawer>(),
            provider.GetService<NpcAppearancePanel>()
        );

    public static DebugTabHeader CreateDesigns(ServiceManager provider)
        => new
        (
            "Designs"u8,
            provider.GetService<DesignManagerPanel>(),
            provider.GetService<DesignConverterPanel>(),
            provider.GetService<DesignTesterPanel>(),
            provider.GetService<AutoDesignPanel>()
        );

    public static DebugTabHeader CreateState(ServiceManager provider)
        => new
        (
            "State"u8,
            provider.GetService<ActiveStatePanel>(),
            provider.GetService<RetainedStatePanel>(),
            provider.GetService<FunPanel>()
        );

    public static DebugTabHeader CreateUnlocks(ServiceManager provider)
        => new
        (
            "Unlocks"u8,
            provider.GetService<CustomizationUnlockPanel>(),
            provider.GetService<ItemUnlockPanel>(),
            provider.GetService<UnlockableItemsPanel>(),
            provider.GetService<InventoryPanel>()
        );
}
