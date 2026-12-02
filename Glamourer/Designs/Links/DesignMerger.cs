using Glamourer.Api.Enums;
using Glamourer.Automation;
using Glamourer.Config;
using Glamourer.GameData;
using Glamourer.Interop.Material;
using Glamourer.Services;
using Glamourer.State;
using Glamourer.Unlocks;
using ImSharp;
using Luna;
using Penumbra.GameData.Enums;
using Penumbra.GameData.Structs;

namespace Glamourer.Designs.Links;

public class DesignMerger(
    DesignManager designManager,
    CustomizeService customizeService,
    Configuration config,
    ItemUnlockManager itemUnlocks,
    CustomizeUnlockManager customizeUnlocks) : IScopedService
{
    public MergedDesign Merge(LinkContainer designs, in CustomizeArray currentCustomize, in DesignData baseRef, bool respectOwnership,
        bool modAssociations)
        => Merge(designs.Select(d => ((IDesignStandIn)d.Link, d.Type, JobFlag.All)), currentCustomize, baseRef, respectOwnership,
            modAssociations);

    public MergedDesign Merge(IEnumerable<(IDesignStandIn, ApplicationType, JobFlag)> designs, in CustomizeArray currentCustomize,
        in DesignData baseRef, bool respectOwnership, bool modAssociations)
    {
        var ret = new MergedDesign(designManager);
        ret.Design.SetCustomize(customizeService, currentCustomize);
        var           startBodyType        = currentCustomize.BodyType;
        CustomizeFlag fixFlags             = 0;
        var           mutableMaterialSlots = ModelCombinedSlotsExtensions.All;
        respectOwnership &= config.UnlockedItemMode;
        foreach (var (design, type, jobs) in designs)
        {
            if (type is 0)
                continue;

            ref readonly var data   = ref design.GetDesignData(baseRef);
            var              source = design.AssociatedSource();

            if (!data.IsHuman)
                continue;

            var collection = type.ApplyWhat(design);
            ReduceMeta(data, collection.Meta, ret, source);
            ReduceCustomize(data, collection.Customize, ref fixFlags, ret, source, respectOwnership, startBodyType);
            ReduceEquip(data, collection.Equip, ret, source, respectOwnership);
            ReduceBonusItems(data, collection.BonusItem, ret, source, respectOwnership);
            ReduceMainhands(data, jobs, collection.Equip, ret, source, respectOwnership);
            ReduceOffhands(data, jobs, collection.Equip, ret, source, respectOwnership);
            ReduceCrests(data, collection.Crest, ret, source);
            ReduceParameters(data, collection.Parameters, ret, source);
            ReduceMods(design as Design, ret, modAssociations);
            if (design is Design profileDesign)
                foreach (var (id, action) in profileDesign.CustomizePlusActions)
                    ret.CustomizePlusActions.TryAdd(id, action);
            if (type.HasFlag(ApplicationType.GearCustomization))
                ReduceMaterials(design, mutableMaterialSlots, ret);
            if (design.ForcedRedraw)
                ret.ForcedRedraw = true;
            ret.ResetAdvancedDyes |= design.ResetAdvancedDyes | design.RevertAdvancedDyes;
            if (design.ResetTemporarySettings)
                ret.ResetTemporarySettings = true;
            mutableMaterialSlots &= ~design.RevertAdvancedDyes;
        }

        ApplyFixFlags(ret, fixFlags);
        return ret;
    }


    private static void ReduceMaterials(IDesignStandIn designStandIn, ModelCombinedSlots mutableMaterialSlots, MergedDesign ret)
    {
        if (designStandIn is not DesignBase design)
            return;

        var materials = ret.Design.GetMaterialDataRef();
        foreach (var (key, value) in design.Materials.Where(p => p.Item2.Enabled))
        {
            var index = MaterialValueIndex.FromKey(key);
            if (mutableMaterialSlots.HasFlag(index.ToCombinedSlot()))
                materials.TryAddValue(index, value);
        }
    }

    private static void ReduceMods(Design? design, MergedDesign ret, bool modAssociations)
    {
        if (design == null || !modAssociations)
            return;

        foreach (var (mod, settings) in design.AssociatedMods)
            ret.AssociatedMods.TryAdd(mod, settings);
    }

    private static void ReduceMeta(in DesignData design, MetaFlag applyMeta, MergedDesign ret, StateSource source)
    {
        applyMeta &= ~ret.Design.Application.Meta;
        if (applyMeta == 0)
            return;

        foreach (var index in MetaExtensions.AllRelevant)
        {
            if (!applyMeta.HasFlag(index.ToFlag()))
                continue;

            ret.Design.SetApplyMeta(index, true);
            ret.Design.GetDesignDataRef().SetMeta(index, design.GetMeta(index));
            ret.Sources[index] = source;
        }
    }

    private static void ReduceCrests(in DesignData design, CrestFlag crestFlags, MergedDesign ret, StateSource source)
    {
        crestFlags &= ~ret.Design.Application.Crest;
        if (crestFlags == 0)
            return;

        foreach (var slot in CrestExtensions.AllRelevantSet)
        {
            if (!crestFlags.HasFlag(slot))
                continue;

            ret.Design.GetDesignDataRef().SetCrest(slot, design.Crest(slot));
            ret.Design.SetApplyCrest(slot, true);
            ret.Sources[slot] = source;
        }
    }

    private static void ReduceParameters(in DesignData design, CustomizeParameterFlag parameterFlags, MergedDesign ret,
        StateSource source)
    {
        parameterFlags &= ~ret.Design.Application.Parameters;
        if (parameterFlags is 0)
            return;

        foreach (var flag in CustomizeParameterExtensions.AllFlags)
        {
            if (!parameterFlags.HasFlag(flag))
                continue;

            ret.Design.GetDesignDataRef().Parameters.Set(flag, design.Parameters[flag]);
            ret.Design.SetApplyParameter(flag, true);
            ret.Sources[flag] = source;
        }
    }

    private void ReduceEquip(in DesignData design, EquipFlag equipFlags, MergedDesign ret, StateSource source,
        bool respectOwnership)
    {
        equipFlags &= ~ret.Design.Application.Equip;
        if (equipFlags is 0)
            return;

        foreach (var slot in EquipSlotExtensions.EqdpSlots)
        {
            var flag = slot.ToFlag();

            if (equipFlags.HasFlag(flag))
            {
                var item = design.Item(slot);
                if (!respectOwnership || itemUnlocks.IsUnlocked(item.Id, out _))
                    ret.Design.GetDesignDataRef().SetItem(slot, item);
                ret.Design.SetApplyEquip(slot, true);
                ret.Sources[slot, false] = source;
            }

            var stainFlag = slot.ToStainFlag();
            if (equipFlags.HasFlag(stainFlag))
            {
                ret.Design.GetDesignDataRef().SetStain(slot, design.Stain(slot));
                ret.Design.SetApplyStain(slot, true);
                ret.Sources[slot, true] = source;
            }
        }

        if (equipFlags.HasFlag(EquipFlag.MainhandStain))
        {
            ret.Design.GetDesignDataRef().SetStain(EquipSlot.MainHand, design.Stain(EquipSlot.MainHand));
            ret.Design.SetApplyStain(EquipSlot.MainHand, true);
            ret.Sources[EquipSlot.MainHand, true] = source;
        }

        if (equipFlags.HasFlag(EquipFlag.OffhandStain) && design.MainhandType.ValidOffhand() is not FullEquipType.Unknown)
        {
            ret.Design.GetDesignDataRef().SetStain(EquipSlot.OffHand, design.Stain(EquipSlot.OffHand));
            ret.Design.SetApplyStain(EquipSlot.OffHand, true);
            ret.Sources[EquipSlot.OffHand, true] = source;
        }
    }

    private void ReduceBonusItems(in DesignData design, BonusItemFlag bonusItems, MergedDesign ret, StateSource source, bool respectOwnership)
    {
        bonusItems &= ~ret.Design.Application.BonusItem;
        if (bonusItems is 0)
            return;

        foreach (var slot in BonusExtensions.AllFlags.Where(b => bonusItems.HasFlag(b)))
        {
            var item = design.BonusItem(slot);
            if (!respectOwnership || true) // TODO 20260824 maybe check unlocks
                ret.Design.GetDesignDataRef().SetBonusItem(slot, item);
            ret.Design.SetApplyBonusItem(slot, true);
            ret.Sources[slot] = source;
        }
    }

    private void ReduceMainhands(in DesignData design, JobFlag allowedJobs, EquipFlag equipFlags, MergedDesign ret, StateSource source,
        bool respectOwnership)
    {
        if (!equipFlags.HasFlag(EquipFlag.Mainhand))
            return;

        var weapon = design.Item(EquipSlot.MainHand);
        if (respectOwnership && !itemUnlocks.IsUnlocked(weapon.Id, out _))
            return;

        if (!ret.Design.DoApplyEquip(EquipSlot.MainHand))
        {
            ret.Design.SetApplyEquip(EquipSlot.MainHand, true);
            ret.Design.GetDesignDataRef().SetItem(EquipSlot.MainHand, weapon);
        }

        ret.Weapons.TryAdd(weapon.Type, weapon, source, allowedJobs);
    }

    private void ReduceOffhands(in DesignData design, JobFlag allowedJobs, EquipFlag equipFlags, MergedDesign ret, StateSource source,
        bool respectOwnership)
    {
        if (!equipFlags.HasFlag(EquipFlag.Offhand))
            return;

        if (design.MainhandType.ValidOffhand() is FullEquipType.Unknown && !equipFlags.HasFlag(EquipFlag.Mainhand))
            return;

        var weapon = design.Item(EquipSlot.OffHand);
        if (respectOwnership && !itemUnlocks.IsUnlocked(weapon.Id, out _))
            return;

        if (!ret.Design.DoApplyEquip(EquipSlot.OffHand))
        {
            ret.Design.SetApplyEquip(EquipSlot.OffHand, true);
            ret.Design.GetDesignDataRef().SetItem(EquipSlot.OffHand, weapon);
        }

        if (weapon.Valid)
            ret.Weapons.TryAdd(weapon.Type, weapon, source, allowedJobs);
    }

    private void ReduceCustomize(in DesignData design, CustomizeFlag customizeFlags, ref CustomizeFlag fixFlags, MergedDesign ret,
        StateSource source, bool respectOwnership, CustomizeValue startBodyType)
    {
        customizeFlags &= ~ret.Design.ApplyCustomizeExcludingBodyType;
        if (ret.Design.DesignData.Customize.BodyType != startBodyType)
            customizeFlags &= ~CustomizeFlag.BodyType;

        if (customizeFlags == 0)
            return;

        // Skip anything not human.
        if (!ret.Design.DesignData.IsHuman || !design.IsHuman)
            return;

        var customize = ret.Design.DesignData.Customize;
        if (customizeFlags.HasFlag(CustomizeFlag.Clan))
        {
            fixFlags |= customizeService.ChangeClan(ref customize, design.Customize.Clan);
            ret.Design.SetApplyCustomize(CustomizeIndex.Clan, true);
            ret.Design.SetApplyCustomize(CustomizeIndex.Race, true);
            customizeFlags                   &= ~(CustomizeFlag.Clan | CustomizeFlag.Race);
            ret.Sources[CustomizeIndex.Clan] =  source;
            ret.Sources[CustomizeIndex.Race] =  source;
        }

        if (customizeFlags.HasFlag(CustomizeFlag.Gender))
        {
            fixFlags |= customizeService.ChangeGender(ref customize, design.Customize.Gender);
            ret.Design.SetApplyCustomize(CustomizeIndex.Gender, true);
            customizeFlags                     &= ~CustomizeFlag.Gender;
            ret.Sources[CustomizeIndex.Gender] =  source;
        }

        if (customizeFlags.HasFlag(CustomizeFlag.Face))
        {
            customize[CustomizeIndex.Face] = design.Customize.Face;
            ret.Design.SetApplyCustomize(CustomizeIndex.Face, true);
            customizeFlags                   &= ~CustomizeFlag.Face;
            ret.Sources[CustomizeIndex.Face] =  source;
        }

        if (customizeFlags.HasFlag(CustomizeFlag.BodyType))
        {
            customize[CustomizeIndex.BodyType]   =  design.Customize.BodyType;
            customizeFlags                       &= ~CustomizeFlag.BodyType;
            ret.Sources[CustomizeIndex.BodyType] =  source;
        }

        var set  = customizeService.Manager.GetSet(customize.Clan, customize.Gender);
        var face = customize.Face;
        foreach (var index in CustomizeIndex.Values)
        {
            var flag = index.ToFlag();
            if (!customizeFlags.HasFlag(flag))
                continue;

            var value = design.Customize[index];
            if (!CustomizeService.IsCustomizationValid(set, face, index, value, out var data))
                continue;

            if (data.HasValue && respectOwnership && !customizeUnlocks.IsUnlocked(data.Value, out _))
                continue;

            customize[index] = data?.Value ?? value;
            ret.Design.SetApplyCustomize(index, true);
            ret.Sources[index] =  source;
            fixFlags           &= ~flag;
        }

        ret.Design.SetCustomize(customizeService, customize);
    }

    private static void ApplyFixFlags(MergedDesign ret, CustomizeFlag fixFlags)
    {
        if (fixFlags == 0)
            return;

        var source = ret.Design.DoApplyCustomize(CustomizeIndex.Clan)
            ? ret.Sources[CustomizeIndex.Clan]
            : ret.Sources[CustomizeIndex.Gender];
        foreach (var index in CustomizeIndex.Values)
        {
            var flag = index.ToFlag();
            if (!fixFlags.HasFlag(flag))
                continue;

            ret.Sources[index] = source;
            ret.Design.SetApplyCustomize(index, true);
        }
    }
}
