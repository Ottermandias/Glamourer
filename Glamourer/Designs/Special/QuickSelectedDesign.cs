using System.Text.Json;
using Glamourer.Automation;
using Glamourer.Gui;
using Glamourer.Interop.Material;
using Glamourer.State;
using Luna;
using Penumbra.GameData.Enums;
using Penumbra.GameData.Structs;

namespace Glamourer.Designs.Special;

public class QuickSelectedDesign(QuickDesignCombo combo) : IDesignStandIn, IScopedService
{
    public const string SerializedName = "//QuickSelection";
    public const string ResolvedName   = "Quick Design Bar Selection";

    public bool Equals(IDesignStandIn? other)
        => other is QuickSelectedDesign;

    public string ResolveName(bool incognito)
        => ResolvedName;

    public Design? CurrentDesign
        => combo.QuickDesign;

    public ref readonly DesignData GetDesignData(in DesignData baseRef)
    {
        if (combo.QuickDesign is not null)
            return ref combo.QuickDesign.GetDesignData(baseRef);

        return ref baseRef;
    }

    public IReadOnlyList<(uint, MaterialValueDesign)> GetMaterialData()
        => combo.QuickDesign?.GetMaterialData() ?? [];

    public string SerializeName()
        => SerializedName;

    public StateSource AssociatedSource()
        => StateSource.Manual;

    public IEnumerable<(IDesignStandIn Design, ApplicationType Flags, JobFlag Jobs)> AllLinks(bool newApplication,
        Predicate<DesignConditions>? condition)
        => combo.QuickDesign?.AllLinks(newApplication, condition) ?? [];

    public void AddData(Utf8JsonWriter _)
    { }

    public void ParseData(in JsonElement _)
    { }

    public bool ChangeData(object data)
        => false;

    public bool ForcedRedraw
        => combo.QuickDesign?.ForcedRedraw ?? false;

    public ModelCombinedSlots ResetAdvancedDyes
        => combo.QuickDesign?.ResetAdvancedDyes ?? 0;

    public bool ResetTemporarySettings
        => combo.QuickDesign?.ResetTemporarySettings ?? false;

    public ModelCombinedSlots RevertAdvancedDyes
        => combo.QuickDesign?.RevertAdvancedDyes ?? 0;
}
