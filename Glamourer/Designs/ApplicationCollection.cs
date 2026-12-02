using Glamourer.Api.Enums;
using Glamourer.GameData;
using ImSharp;
using Penumbra.GameData.Enums;

namespace Glamourer.Designs;

public record struct ApplicationCollection(
    EquipFlag Equip,
    BonusItemFlag BonusItem,
    CustomizeFlag CustomizeRaw,
    CrestFlag Crest,
    CustomizeParameterFlag Parameters,
    MetaFlag Meta)
{
    public static readonly ApplicationCollection All = new(EquipFlagExtensions.All, BonusExtensions.All,
        CustomizeFlagExtensions.AllRelevant, CrestExtensions.AllRelevant, CustomizeParameterExtensions.All, MetaExtensions.All);

    public static readonly ApplicationCollection None = new(0, 0, CustomizeFlag.BodyType, 0, 0, 0);

    public static readonly ApplicationCollection Equipment = new(EquipFlagExtensions.All, BonusExtensions.All,
        CustomizeFlag.BodyType, CrestExtensions.AllRelevant, 0,
        MetaFlag.HatState | MetaFlag.WeaponState | MetaFlag.VisorState | MetaFlag.EarState);

    public static readonly ApplicationCollection Customizations = new(0, 0, CustomizeFlagExtensions.AllRelevant, 0,
        CustomizeParameterExtensions.All, MetaFlag.Wetness);

    public static readonly ApplicationCollection Default = new(EquipFlagExtensions.All, BonusExtensions.All,
        CustomizeFlagExtensions.AllRelevant, CrestExtensions.AllRelevant, 0,
        MetaFlag.HatState | MetaFlag.VisorState | MetaFlag.WeaponState | MetaFlag.EarState);

    public static ApplicationCollection FromKeys()
        => (Im.Io.KeyControl, Im.Io.KeyShift) switch
        {
            (false, false) => All,
            (true, true)   => All,
            (true, false)  => Equipment,
            (false, true)  => Customizations,
        };

    public CustomizeFlag Customize
    {
        get => CustomizeRaw;
        set => CustomizeRaw = value | CustomizeFlag.BodyType;
    }

    public void RemoveEquip()
    {
        Equip     =  0;
        BonusItem =  0;
        Crest     =  0;
        Meta      &= ~(MetaFlag.HatState | MetaFlag.VisorState | MetaFlag.WeaponState | MetaFlag.EarState);
    }

    public void RemoveCustomize()
    {
        Customize  =  0;
        Parameters =  0;
        Meta       &= MetaFlag.Wetness;
    }

    public static ApplicationCollection FromUpdateFlags(DesignUpdateFlag flags)
    {
        var equipMask = (flags & (DesignUpdateFlag.SkipEquipment | DesignUpdateFlag.SkipStains)) switch
        {
            DesignUpdateFlag.SkipEquipment => EquipFlagExtensions.AllStains,
            DesignUpdateFlag.SkipStains    => EquipFlagExtensions.AllItems,
            0                              => EquipFlagExtensions.All,
            _                              => default,
        };
        var bonusMask     = flags.HasFlag(DesignUpdateFlag.SkipBonusItems) ? default : BonusExtensions.All;
        var customizeMask = flags.HasFlag(DesignUpdateFlag.SkipCustomize) ? CustomizeFlag.BodyType : CustomizeFlagExtensions.AllRelevant;
        var crestMask     = flags.HasFlag(DesignUpdateFlag.SkipCrests) ? default : CrestExtensions.AllRelevant;
        var parameterMask = flags.HasFlag(DesignUpdateFlag.SkipParameters) ? default : CustomizeParameterExtensions.All;
        var metaMask = flags.HasFlag(DesignUpdateFlag.SkipMeta) ? default : MetaExtensions.All;
        return new ApplicationCollection(equipMask, bonusMask, customizeMask, crestMask, parameterMask, metaMask);
    }

    public ApplicationCollection Restrict(ApplicationCollection old)
        => new(old.Equip & Equip, old.BonusItem & BonusItem, (old.Customize & Customize) | CustomizeFlag.BodyType, old.Crest & Crest,
            old.Parameters & Parameters, old.Meta & Meta);

    public ApplicationCollection CloneSecure()
        => new(Equip & EquipFlagExtensions.All, BonusItem & BonusExtensions.All,
            (Customize & CustomizeFlagExtensions.AllRelevant) | CustomizeFlag.BodyType, Crest & CrestExtensions.AllRelevant,
            Parameters & CustomizeParameterExtensions.All, Meta & MetaExtensions.All);
}
