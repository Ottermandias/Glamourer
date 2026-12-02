using Dalamud.Interface.ImGuiNotification;
using Dalamud.Utility;
using Glamourer.Api.Enums;
using Glamourer.Config;
using Glamourer.Designs.History;
using Glamourer.Designs.Links;
using Glamourer.Events;
using Glamourer.GameData;
using Glamourer.Interop.Material;
using Glamourer.Interop.CustomizePlus;
using Glamourer.Services;
using Luna;
using Penumbra.GameData.DataContainers;
using Penumbra.GameData.Enums;
using System.Text.Json;


namespace Glamourer.Designs;

public sealed class DesignManager : DesignEditor, IScopedService
{
    public readonly  DesignStorage  Designs;
    private readonly HumanModelList _humans;

    public DesignManager(SaveService saveService, ItemManager items, CustomizeService customizations,
        DesignChanged @event, HumanModelList humans, DesignStorage storage, DesignLinkLoader designLinkLoader, Configuration config)
        : base(saveService, @event, customizations, items, config)
    {
        Designs = storage;
        _humans = humans;

        LoadDesigns(designLinkLoader);
        CreateDesignFolder(saveService);
        MigrateOldDesigns();
        designLinkLoader.SetAllObjects();
    }

    #region Design Management

    /// <summary>
    /// Clear currently loaded designs and load all designs anew from file.
    /// Invalid data is fixed, but changes are not saved until manual changes.
    /// </summary>
    private void LoadDesigns(DesignLinkLoader linkLoader)
    {
        _humans.Awaiter.Wait();
        Customizations.Awaiter.Wait();
        Items.ItemData.Awaiter.Wait();

        var stopwatch = Stopwatch.StartNew();
        Designs.Clear();
        var                                 skipped = 0;
        ThreadLocal<List<(Design, string)>> designs = new(() => [], true);
        Parallel.ForEach(SaveService.FileNames.Designs(), (f, s) =>
        {
            try
            {
                var design = LoadDesign(linkLoader, f);
                designs.Value!.Add((design, f));
            }
            catch (Exception ex)
            {
                Glamourer.Log.Error($"Could not load design {Path.GetFileNameWithoutExtension(f)}, skipped:\n{ex}");
                Interlocked.Increment(ref skipped);
            }
        });

        List<(Design, string)> invalidNames = [];
        foreach (var (design, path) in designs.Values.SelectMany(v => v))
        {
            if (design.Identifier.ToString() != Path.GetFileNameWithoutExtension(path))
                invalidNames.Add((design, path));
            if (Designs.Contains(design.Identifier))
            {
                Glamourer.Log.Error($"Could not load design, skipped: Identifier {design.Identifier} was not unique.");
                ++skipped;
                continue;
            }

            design.Index = Designs.Count;
            Designs.Add(design);
        }

        var failed = MoveInvalidNames(invalidNames);
        if (invalidNames.Count > 0)
            Glamourer.Log.Information(
                $"Moved {invalidNames.Count - failed} designs to correct names.{(failed > 0 ? $" Failed to move {failed} designs to correct names." : string.Empty)}");

        Glamourer.Log.Information(
            $"Loaded {Designs.Count} designs in {stopwatch.ElapsedMilliseconds} ms.{(skipped > 0 ? $" Skipped loading {skipped} designs due to errors." : string.Empty)}");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ReloadedAll, null!));
    }

    /// <summary> Create a new temporary design without adding it to the manager. </summary>
    public DesignBase CreateTemporary()
        => new(Customizations, Items);

    /// <summary> Create a new design of a given name. </summary>
    public Design CreateEmpty(string name, bool handlePath)
    {
        var (actualName, path) = ParseName(name, handlePath);
        var design = new Design(Customizations, Items)
        {
            CreationDate           = DateTimeOffset.UtcNow,
            LastEdit               = DateTimeOffset.UtcNow,
            Identifier             = CreateNewGuid(),
            Name                   = actualName,
            Index                  = Designs.Count,
            ForcedRedraw           = Config.DefaultDesignSettings.AlwaysForceRedrawing,
            ResetAdvancedDyes      = Config.DefaultDesignSettings.ResetAdvancedDyes ? ModelCombinedSlotsExtensions.All : 0,
            QuickDesign            = Config.DefaultDesignSettings.ShowQuickDesignBar,
            ResetTemporarySettings = Config.DefaultDesignSettings.ResetTemporarySettings,
        };
        design.SetWriteProtected(Config.DefaultDesignSettings.Locked);
        Designs.Add(design);
        Glamourer.Log.Debug($"Added new design {design.Identifier}.");
        SaveService.ImmediateSave(design);
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.Created, design, new CreationTransaction(actualName, path)));
        return design;
    }

    /// <summary> Create a new design cloning a given temporary design. </summary>
    public Design CreateClone(DesignBase clone, string name, bool handlePath)
    {
        var (actualName, path) = ParseName(name, handlePath);
        var design = new Design(clone)
        {
            CreationDate           = DateTimeOffset.UtcNow,
            LastEdit               = DateTimeOffset.UtcNow,
            Identifier             = CreateNewGuid(),
            Name                   = actualName,
            Index                  = Designs.Count,
            ForcedRedraw           = Config.DefaultDesignSettings.AlwaysForceRedrawing,
            ResetAdvancedDyes      = Config.DefaultDesignSettings.ResetAdvancedDyes ? ModelCombinedSlotsExtensions.All : 0,
            QuickDesign            = Config.DefaultDesignSettings.ShowQuickDesignBar,
            ResetTemporarySettings = Config.DefaultDesignSettings.ResetTemporarySettings,
        };

        design.SetWriteProtected(Config.DefaultDesignSettings.Locked);
        Designs.Add(design);
        Glamourer.Log.Debug($"Added new design {design.Identifier} by cloning Temporary Design.");
        SaveService.ImmediateSave(design);
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.Created, design, new CreationTransaction(actualName, path)));
        return design;
    }

    /// <summary> Create a new design cloning a given design. </summary>
    public Design CreateClone(Design clone, string name, bool handlePath)
    {
        var (actualName, path) = ParseName(name, handlePath);
        var design = new Design(clone)
        {
            CreationDate = DateTimeOffset.UtcNow,
            LastEdit     = DateTimeOffset.UtcNow,
            Identifier   = CreateNewGuid(),
            Name         = actualName,
            Index        = Designs.Count,
        };
        design.SetWriteProtected(Config.DefaultDesignSettings.Locked);
        Designs.Add(design);
        Glamourer.Log.Debug(
            $"Added new design {design.Identifier} by cloning {clone.Identifier.ToString()}.");
        SaveService.ImmediateSave(design);
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.Created, design, new CreationTransaction(actualName, path)));
        return design;
    }

    /// <summary> Delete a design. </summary>
    public void Delete(Design design)
    {
        foreach (var d in Designs.Skip(design.Index + 1))
            --d.Index;
        Designs.RemoveAt(design.Index);
        SaveService.ImmediateDelete(design);
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.Deleted, design));
    }

    #endregion

    #region Edit Information

    /// <summary> Rename a design. </summary>
    public void Rename(Design design, string newName)
    {
        var oldName = design.Name;
        if (oldName == newName)
            return;

        design.Name     = newName;
        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Renamed design {design.Identifier}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.Renamed, design, new RenameTransaction(oldName, newName)));
    }

    /// <summary> Change the description of a design. </summary>
    public void ChangeDescription(Design design, string description)
    {
        var oldDescription = design.Description;
        if (oldDescription == description)
            return;

        design.Description = description;
        design.LastEdit    = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Changed description of design {design.Identifier}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ChangedDescription, design,
            new DescriptionTransaction(oldDescription, description)));
    }

    /// <summary> Change the associated color of a design. </summary>
    public void ChangeColor(Design design, string newColor)
    {
        var oldColor = design.Color;
        if (oldColor == newColor)
            return;

        design.Color    = newColor;
        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Changed color of design {design.Identifier}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ChangedColor, design,
            new DesignColorTransaction(oldColor, newColor)));
    }

    /// <summary> Add a new tag to a design. The tags remain sorted. </summary>
    public void AddTag(Design design, string tag)
    {
        if (design.Tags.Contains(tag))
            return;

        design.Tags     = design.Tags.Append(tag).OrderBy(t => t).ToArray();
        design.LastEdit = DateTimeOffset.UtcNow;
        var idx = design.Tags.AsEnumerable().IndexOf(tag);
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Added tag {tag} at {idx} to design {design.Identifier}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.AddedTag, design, new TagAddedTransaction(tag, idx)));
    }

    /// <summary> Remove a tag from a design by its index. </summary>
    public void RemoveTag(Design design, int tagIdx)
    {
        if (tagIdx < 0 || tagIdx >= design.Tags.Length)
            return;

        var oldTag = design.Tags[tagIdx];
        design.Tags     = design.Tags.Take(tagIdx).Concat(design.Tags.Skip(tagIdx + 1)).ToArray();
        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Removed tag {oldTag} at {tagIdx} from design {design.Identifier}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.RemovedTag, design, new TagRemovedTransaction(oldTag, tagIdx)));
    }

    /// <summary> Rename a tag from a design by its index. The tags stay sorted.</summary>
    public void RenameTag(Design design, int tagIdx, string newTag)
    {
        var oldTag = design.Tags[tagIdx];
        if (oldTag == newTag)
            return;

        design.Tags[tagIdx] = newTag;
        Array.Sort(design.Tags);
        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Renamed tag {oldTag} at {tagIdx} to {newTag} in design {design.Identifier} and reordered tags.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ChangedTag, design,
            new TagChangedTransaction(oldTag, newTag, tagIdx, design.Tags.AsEnumerable().IndexOf(newTag))));
    }

    /// <summary> Add an associated mod to a design. </summary>
    public void AddMod(Design design, in ModIdentifier mod, in SettingPresetData settings)
    {
        if (!design.AssociatedMods.TryAdd(mod, settings))
            return;

        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Added associated mod {mod.Identifier} to design {design.Identifier}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.AddedMod, design, new ModAddedTransaction(mod, settings)));
    }

    /// <summary> Remove an associated mod from a design. </summary>
    public void RemoveMod(Design design, in ModIdentifier mod)
    {
        if (!design.AssociatedMods.Remove(mod, out var settings))
            return;

        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Removed associated mod {mod.Identifier} from design {design.Identifier}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.RemovedMod, design, new ModRemovedTransaction(mod, settings)));
    }

    /// <summary> Add or update an associated mod to a design. </summary>
    public void UpdateMod(Design design, in ModIdentifier mod, in SettingPresetData settings)
    {
        var hasOldSettings = design.AssociatedMods.TryGetValue(mod, out var oldSettings);
        design.AssociatedMods[mod] = settings;
        design.LastEdit            = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        if (hasOldSettings)
        {
            Glamourer.Log.Debug($"Updated associated mod {mod.Identifier} from design {design.Identifier}.");
            DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.UpdatedMod, design,
                new ModUpdatedTransaction(mod, oldSettings, settings)));
        }
        else
        {
            Glamourer.Log.Debug($"Added associated mod {mod.Identifier} from design {design.Identifier}.");
            DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.AddedMod, design, new ModAddedTransaction(mod, settings)));
        }
    }

    public void SetCustomizePlusAction(Design design, Guid id, CustomizePlusAction action)
    {
        if (design.WriteProtected() || id == Guid.Empty)
            return;

        var old = design.CustomizePlusActions.GetValueOrDefault(id);
        if (old == action)
            return;

        if (action is CustomizePlusAction.Ignore)
            design.CustomizePlusActions.Remove(id);
        else
            design.CustomizePlusActions[id] = action;
        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ChangedCustomizePlusProfile, design,
            new CustomizePlusActionTransaction(id, old, action)));
    }

    /// <summary> Set the write protection status of a design. </summary>
    public void SetWriteProtection(Design design, bool value)
    {
        if (!design.SetWriteProtected(value))
            return;

        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set design {design.Identifier} to {(value ? "no longer be " : string.Empty)} write-protected.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.WriteProtection, design));
    }

    /// <summary> Set the quick design bar display status of a design. </summary>
    public void SetQuickDesign(Design design, bool value)
    {
        if (value == design.QuickDesign)
            return;

        design.QuickDesign = value;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug(
            $"Set design {design.Identifier} to {(!value ? "no longer be " : string.Empty)} displayed in the quick design bar.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.QuickDesignBar, design));
    }

    #endregion

    #region Edit Application Rules

    public void ChangeForcedRedraw(Design design, bool forcedRedraw)
    {
        if (design.ForcedRedraw == forcedRedraw)
            return;

        design.ForcedRedraw = forcedRedraw;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set {design.Identifier} to {(forcedRedraw ? string.Empty : "not")} force redraws.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ForceRedraw, design));
    }

    public void ChangeResetAdvancedDyes(Design design, ModelCombinedSlots resetAdvancedDyes)
    {
        if (design.ResetAdvancedDyes == resetAdvancedDyes)
            return;

        var old = design.ResetAdvancedDyes;
        design.ResetAdvancedDyes = resetAdvancedDyes;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set {design.Identifier} to reset advanced dyes for slots {resetAdvancedDyes}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ResetAdvancedDyes, design,
            new ResetAdvancedDyesTransaction(old, resetAdvancedDyes)));
    }

    public void ChangeResetTemporarySettings(Design design, bool resetTemporarySettings)
    {
        if (design.ResetTemporarySettings == resetTemporarySettings)
            return;

        design.ResetTemporarySettings = resetTemporarySettings;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set {design.Identifier} to {(resetTemporarySettings ? string.Empty : "not")} reset temporary settings.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ResetTemporarySettings, design));
    }

    public void ChangeRevertAdvancedDyes(Design design, ModelCombinedSlots revertAdvancedDyes)
    {
        if (design.RevertAdvancedDyes == revertAdvancedDyes)
            return;

        var old = design.RevertAdvancedDyes;
        design.RevertAdvancedDyes = revertAdvancedDyes;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set {design.Identifier} to revert advanced dyes for slots {revertAdvancedDyes}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ResetAdvancedDyes, design,
            new SlotMaterialRevertTransaction(old, revertAdvancedDyes)));
    }

    /// <summary> Change whether to apply a specific customize value. </summary>
    public void ChangeApplyCustomize(Design design, CustomizeIndex idx, bool value)
    {
        if (!design.SetApplyCustomize(idx, value))
            return;

        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set applying of customization {idx.ToName()} to {value}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ApplyCustomize, design,
            new ApplicationTransaction(idx, !value, value)));
    }

    /// <summary> Change whether to apply a specific equipment piece. </summary>
    public void ChangeApplyItem(Design design, EquipSlot slot, bool value)
    {
        if (!design.SetApplyEquip(slot, value))
            return;

        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set applying of {slot} equipment piece to {value}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ApplyEquip, design,
            new ApplicationTransaction((slot, false), !value, value)));
    }

    /// <summary> Change whether to apply a specific equipment piece. </summary>
    public void ChangeApplyBonusItem(Design design, BonusItemFlag slot, bool value)
    {
        if (!design.SetApplyBonusItem(slot, value))
            return;

        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set applying of {slot} bonus item to {value}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ApplyBonusItem, design,
            new ApplicationTransaction(slot, !value, value)));
    }

    /// <summary> Change whether to apply a specific stain. </summary>
    public void ChangeApplyStains(Design design, EquipSlot slot, bool value)
    {
        if (!design.SetApplyStain(slot, value))
            return;

        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set applying of stain of {slot} equipment piece to {value}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ApplyStain, design,
            new ApplicationTransaction((slot, true), !value, value)));
    }

    /// <summary> Change whether to apply a specific crest visibility. </summary>
    public void ChangeApplyCrest(Design design, CrestFlag slot, bool value)
    {
        if (!design.SetApplyCrest(slot, value))
            return;

        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set applying of crest visibility of {slot} equipment piece to {value}.");
        DesignChanged.Invoke(
            new DesignChanged.Arguments(DesignChanged.Type.ApplyCrest, design, new ApplicationTransaction(slot, !value, value)));
    }

    /// <summary> Change the application value of one of the meta flags. </summary>
    public void ChangeApplyMeta(Design design, MetaIndex metaIndex, bool value)
    {
        if (!design.SetApplyMeta(metaIndex, value))
            return;

        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set applying of {metaIndex} to {value}.");
        DesignChanged.Invoke(
            new DesignChanged.Arguments(DesignChanged.Type.Other, design, new ApplicationTransaction(metaIndex, !value, value)));
    }

    /// <summary> Change the application value of a customize parameter. </summary>
    public void ChangeApplyParameter(Design design, CustomizeParameterFlag flag, bool value)
    {
        if (!design.SetApplyParameter(flag, value))
            return;

        design.LastEdit = DateTimeOffset.UtcNow;
        SaveService.QueueSave(design);
        Glamourer.Log.Debug($"Set applying of parameter {flag} to {value}.");
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.ApplyParameter, design,
            new ApplicationTransaction(flag, !value, value)));
    }

    /// <summary> Change multiple application values at once. </summary>
    public void ChangeApplyMulti(Design design, bool? equipment, bool? customization, bool? bonus, bool? parameters, bool? meta, bool? stains,
        bool? materials, bool? crest)
    {
        if (equipment is { } e)
            foreach (var f in EquipSlotExtensions.FullSlots)
                ChangeApplyItem(design, f, e);
        if (stains is { } s)
            foreach (var f in EquipSlotExtensions.FullSlots)
                ChangeApplyStains(design, f, s);
        if (customization is { } c)
            foreach (var f in CustomizationExtensions.All.Where(design.CustomizeSet.IsAvailable).Prepend(CustomizeIndex.Clan)
                         .Prepend(CustomizeIndex.Gender))
                ChangeApplyCustomize(design, f, c);
        if (bonus is { } b)
            foreach (var f in BonusExtensions.AllFlags)
                ChangeApplyBonusItem(design, f, b);
        if (meta is { } m)
            foreach (var f in MetaExtensions.AllRelevant)
                ChangeApplyMeta(design, f, m);
        if (crest is { } cr)
            foreach (var f in CrestExtensions.AllRelevantSet)
                ChangeApplyCrest(design, f, cr);

        if (parameters is { } p)
            foreach (var f in CustomizeParameterExtensions.AllFlags)
                ChangeApplyParameter(design, f, p);

        if (materials is { } ma)
            foreach (var (key, _) in design.GetMaterialData().ToArray())
                ChangeApplyMaterialValue(design, MaterialValueIndex.FromKey(key), ma);
    }

    #endregion

    public void Reload(DesignLinkLoader linkLoader, Design design)
    {
        var file = SaveService.FileNames.DesignFile(design);
        if (!File.Exists(file))
        {
            Glamourer.Messager.NotificationMessage($"Reloading the design {design.DisplayName} failed: The design file does not exist anymore.",
                NotificationType.Warning, false);
            return;
        }

        try
        {
            var copy = LoadDesign(linkLoader, file);
            Rename(design, copy.Name);
            ChangeDescription(design, copy.Description);
            ChangeColor(design, copy.Color);
            if (!design.Tags.SequenceEqual(copy.Tags))
            {
                design.Tags = [];
                foreach (var tag in copy.Tags)
                    AddTag(design, tag);
            }

            design.AssociatedMods.Clear();
            foreach (var (mod, settings) in copy.AssociatedMods)
                AddMod(design, mod, settings);

            SetWriteProtection(design, copy.WriteProtected());
            SetQuickDesign(design, copy.QuickDesign);
            ChangeForcedRedraw(design, copy.ForcedRedraw);
            ChangeResetAdvancedDyes(design, copy.ResetAdvancedDyes);
            ChangeResetTemporarySettings(design, copy.ResetTemporarySettings);
            ChangeRevertAdvancedDyes(design, copy.RevertAdvancedDyes);
            foreach (var customize in CustomizationExtensions.All)
                ChangeApplyCustomize(design, customize, copy.DoApplyCustomize(customize));
            foreach (var item in EquipSlotExtensions.EquipmentSlots)
            {
                ChangeApplyItem(design, item, copy.DoApplyEquip(item));
                ChangeApplyStains(design, item, copy.DoApplyStain(item));
            }

            foreach (var item in BonusExtensions.AllFlags)
                ChangeApplyBonusItem(design, item, copy.DoApplyBonusItem(item));

            foreach (var item in EquipSlotExtensions.WeaponSlots)
            {
                ChangeApplyItem(design, item, copy.DoApplyEquip(item));
                ChangeApplyStains(design, item, copy.DoApplyStain(item));
            }

            foreach (var crest in CrestExtensions.AllRelevantSet)
                ChangeApplyCrest(design, crest, copy.DoApplyCrest(crest));

            foreach (var meta in MetaExtensions.AllRelevant)
                ChangeApplyMeta(design, meta, copy.DoApplyMeta(meta));

            foreach (var parameter in CustomizeParameterExtensions.AllFlags)
                ChangeApplyParameter(design, parameter, copy.DoApplyParameter(parameter));
        }
        catch (Exception ex)
        {
            Glamourer.Messager.NotificationMessage(ex, $"Reloading the design {design.DisplayName} failed: The design file could not be parsed",
                NotificationType.Warning, false);
        }
    }

    private Design LoadDesign(DesignLinkLoader linkLoader, string filename)
    {
        var text = JsonFunctions.ReadUtf8Bytes(filename, out _);
        var data = JsonDocument.Parse(text, JsonFunctions.DocumentOptions);
        return Design.LoadDesign(SaveService, Customizations, Items, linkLoader, data.RootElement);
    }

    public void UndoDesignChange(Design design)
    {
        if (!UndoStore.Remove(design.Identifier, out var otherData))
            return;

        var other = CreateTemporary();
        other.SetDesignData(Customizations, otherData.Item1);
        other.Application = ApplicationCollection.All;
        var materials = other.GetMaterialDataRef();
        foreach (var (key, value) in otherData.Item2)
            materials.AddOrUpdateValue(key, value);
        ApplyDesign(design, other);
        var designMaterials = design.GetMaterialDataRef();
        designMaterials.Clear();
        foreach (var (key, value) in other.Materials)
            designMaterials.AddOrUpdateValue(key, value);
    }

    #region Update

    public void ApplyDesignUpdate(DesignLinkManager links, Design design, DesignBase source, DesignUpdateFlag flags)
    {
        // Handle materials via DesignEditor methods so SkipMaterials is respected and all material events fire.
        var sourceMaterials = source.Materials.ToArray();
        source.GetMaterialDataRef().Clear();

        var restrictions = ApplicationCollection.FromUpdateFlags(flags);
        // Update the design values.
        // ApplicationCollection always keeps BodyType enabled, so align it when SkipCustomize is set to avoid mutating BodyType.
        if (flags.HasFlag(DesignUpdateFlag.SkipCustomize))
            source.GetDesignDataRef().Customize.Set(CustomizeIndex.BodyType, design.DesignData.Customize[CustomizeIndex.BodyType]);
        using (source.TemporarilyRestrictApplication(restrictions))
        {
            ApplyDesign(design, source);
        }

        UpdateApplicationRules(design, source, flags);
        UpdateMaterials(design, sourceMaterials, flags);

        if (source is not Design sourceDesign)
            return;

        UpdateMods(design, sourceDesign, flags);
        UpdateLinks(links, design, sourceDesign, flags);
        UpdateMetadata(design, sourceDesign, flags);
        UpdateSettings(design, sourceDesign, flags);
    }

    private void UpdateApplicationRules(Design design, DesignBase source, DesignUpdateFlag flags)
    {
        if (flags.HasFlag(DesignUpdateFlag.SkipApplicationRules))
            return;

        if (!flags.HasFlag(DesignUpdateFlag.SkipEquipment))
            foreach (var slot in EquipSlotExtensions.FullSlots)
                ChangeApplyItem(design, slot, source.DoApplyEquip(slot));

        if (!flags.HasFlag(DesignUpdateFlag.SkipStains))
            foreach (var slot in EquipSlotExtensions.FullSlots)
                ChangeApplyStains(design, slot, source.DoApplyStain(slot));

        if (!flags.HasFlag(DesignUpdateFlag.SkipBonusItems))
            foreach (var slot in BonusExtensions.AllFlags)
                ChangeApplyBonusItem(design, slot, source.DoApplyBonusItem(slot));

        if (!flags.HasFlag(DesignUpdateFlag.SkipCrests))
            foreach (var slot in CrestExtensions.AllRelevantSet)
                ChangeApplyCrest(design, slot, source.DoApplyCrest(slot));

        if (!flags.HasFlag(DesignUpdateFlag.SkipMeta))
            foreach (var meta in MetaExtensions.AllRelevant)
                ChangeApplyMeta(design, meta, source.DoApplyMeta(meta));

        if (!flags.HasFlag(DesignUpdateFlag.SkipCustomize))
            foreach (var idx in CustomizationExtensions.All)
                ChangeApplyCustomize(design, idx, source.DoApplyCustomize(idx));

        if (!flags.HasFlag(DesignUpdateFlag.SkipParameters))
            foreach (var param in CustomizeParameterExtensions.AllFlags)
                ChangeApplyParameter(design, param, source.DoApplyParameter(param));
    }

    private void UpdateMaterials(Design design, (uint Key, MaterialValueDesign Value)[] sourceMaterials, DesignUpdateFlag flags)
    {
        if (flags.HasFlag(DesignUpdateFlag.SkipMaterials))
            return;

        var updateRules = !flags.HasFlag(DesignUpdateFlag.SkipApplicationRules);
        var sourceKeys  = new HashSet<uint>(sourceMaterials.Length);
        foreach (var (key, value) in sourceMaterials)
        {
            if (updateRules || value.Enabled)
                sourceKeys.Add(key);
        }

        foreach (var (key, _) in design.Materials.ToArray())
        {
            if (!sourceKeys.Contains(key))
                ChangeMaterialValue(design, MaterialValueIndex.FromKey(key), null);
        }

        foreach (var (key, value) in sourceMaterials)
        {
            if (!updateRules && !value.Enabled)
                continue;

            var idx = MaterialValueIndex.FromKey(key);
            ChangeMaterialValue(design, idx, value.Value, value.Mode);
            if (!design.GetMaterialDataRef().TryGetValue(idx, out var current))
                continue;

            if (current.Revert != value.Revert)
                ChangeMaterialRevert(design, idx, value.Revert);
            if (updateRules && current.Enabled != value.Enabled)
                ChangeApplyMaterialValue(design, idx, value.Enabled);
        }
    }

    private void UpdateMods(Design design, Design sourceDesign, DesignUpdateFlag flags)
    {
        if (flags.HasFlag(DesignUpdateFlag.SkipMods))
            return;

        foreach (var mod in design.AssociatedMods.Keys.ToArray())
        {
            if (!sourceDesign.AssociatedMods.ContainsKey(mod))
                RemoveMod(design, mod);
        }

        foreach (var (mod, settings) in sourceDesign.AssociatedMods)
            UpdateMod(design, mod, settings);
    }

    private void UpdateLinks(DesignLinkManager links, Design design, Design sourceDesign, DesignUpdateFlag flags)
    {
        if (flags.HasFlag(DesignUpdateFlag.SkipLinks))
            return;

        for (var i = design.Links.Before.Count - 1; i >= 0; --i)
            links.RemoveDesignLink(design, i, LinkOrder.Before);
        for (var i = design.Links.After.Count - 1; i >= 0; --i)
            links.RemoveDesignLink(design, i, LinkOrder.After);

        AddLinks(links, design, sourceDesign.Links.Before, LinkOrder.Before);
        AddLinks(links, design, sourceDesign.Links.After,  LinkOrder.After);
    }

    private void AddLinks(DesignLinkManager links, Design design, IReadOnlyList<DesignLink> sourceLinks, LinkOrder order)
    {
        var targetList = order is LinkOrder.Before ? design.Links.Before : design.Links.After;
        foreach (var link in sourceLinks)
        {
            var countBefore = targetList.Count;
            links.AddDesignLink(design, link.Link, order);
            if (targetList.Count > countBefore)
            {
                var idx = targetList.Count - 1;
                links.ChangeApplicationType(design, idx, order, link.Type);
                links.ChangeConditions(design, idx, order, link.Conditions);
            }
        }
    }

    private void UpdateMetadata(Design design, Design sourceDesign, DesignUpdateFlag flags)
    {
        if (flags.HasFlag(DesignUpdateFlag.SkipMetadata))
            return;

        if (!string.IsNullOrEmpty(sourceDesign.Name))
            Rename(design, sourceDesign.Name);

        ChangeDescription(design, sourceDesign.Description);
        ChangeColor(design, sourceDesign.Color);
        SetQuickDesign(design, sourceDesign.QuickDesign);

        var sourceTags = new HashSet<string>(sourceDesign.Tags, StringComparer.Ordinal);
        for (var i = design.Tags.Length - 1; i >= 0; --i)
        {
            if (!sourceTags.Contains(design.Tags[i]))
                RemoveTag(design, i);
        }

        foreach (var tag in sourceDesign.Tags)
            AddTag(design, tag);
    }

    private void UpdateSettings(Design design, Design sourceDesign, DesignUpdateFlag flags)
    {
        if (flags.HasFlag(DesignUpdateFlag.SkipSettings))
            return;

        ChangeForcedRedraw(design, sourceDesign.ForcedRedraw);
        ChangeResetAdvancedDyes(design, sourceDesign.ResetAdvancedDyes);
        ChangeRevertAdvancedDyes(design, sourceDesign.RevertAdvancedDyes);
        ChangeResetTemporarySettings(design, sourceDesign.ResetTemporarySettings);
    }

    #endregion

    private void MigrateOldDesigns()
    {
        if (!File.Exists(SaveService.FileNames.MigrationDesignFile))
            return;

        var errors     = 0;
        var skips      = 0;
        var successes  = 0;
        var oldDesigns = Designs.ToList();
        try
        {
            var text = JsonFunctions.ReadUtf8Bytes(SaveService.FileNames.MigrationDesignFile, out _);
            var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(text.Span) ?? [];
            foreach (var (name, base64) in dict)
            {
                try
                {
                    var actualName = Path.GetFileName(name);
                    var design = new Design(Customizations, Items)
                    {
                        CreationDate = File.GetCreationTimeUtc(SaveService.FileNames.MigrationDesignFile),
                        LastEdit     = File.GetLastWriteTimeUtc(SaveService.FileNames.MigrationDesignFile),
                        Identifier   = CreateNewGuid(),
                        Name         = actualName,
                    };
                    design.MigrateBase64Data(Customizations, Items, _humans, Convert.FromBase64String(base64));
                    if (!oldDesigns.Any(d => d.Name == design.Name && d.CreationDate == design.CreationDate))
                    {
                        Add(design, $"Migrated old design to {design.Identifier}.");
                        ++successes;
                    }
                    else
                    {
                        Glamourer.Log.Debug(
                            "Skipped migrating old design because a design of the same name and creation date already existed.");
                        ++skips;
                    }
                }
                catch (Exception ex)
                {
                    Glamourer.Log.Error($"Could not migrate design {name}:\n{ex}");
                    ++errors;
                }
            }

            Glamourer.Log.Information(
                $"Successfully migrated {successes} old designs. Skipped {skips} already migrated designs. Failed to migrate {errors} designs.");
        }
        catch (Exception e)
        {
            Glamourer.Log.Error($"Could not migrate old design file {SaveService.FileNames.MigrationDesignFile}:\n{e}");
        }

        try
        {
            File.Move(SaveService.FileNames.MigrationDesignFile,
                Path.ChangeExtension(SaveService.FileNames.MigrationDesignFile, ".json.bak"), true);
            Glamourer.Log.Information($"Moved migrated design file {SaveService.FileNames.MigrationDesignFile} to backup file.");
        }
        catch (Exception ex)
        {
            Glamourer.Log.Error($"Could not move migrated design file {SaveService.FileNames.MigrationDesignFile} to backup file:\n{ex}");
        }
    }

    /// <summary> Try to ensure existence of the design folder. </summary>
    private static void CreateDesignFolder(SaveService service)
    {
        var ret = service.FileNames.DesignDirectory;
        if (Directory.Exists(ret))
            return;

        try
        {
            Directory.CreateDirectory(ret);
        }
        catch (Exception ex)
        {
            Glamourer.Log.Error($"Could not create design folder directory at {ret}:\n{ex}");
        }
    }

    /// <summary> Move all files that were discovered to have names not corresponding to their identifier to correct names, if possible. </summary>
    /// <returns>The number of files that could not be moved.</returns>
    private int MoveInvalidNames(IEnumerable<(Design, string)> invalidNames)
    {
        var failed = 0;
        foreach (var (design, name) in invalidNames)
        {
            try
            {
                var correctName = SaveService.FileNames.DesignFile(design);
                File.Move(name, correctName, false);
                Glamourer.Log.Information($"Moved invalid design file from {Path.GetFileName(name)} to {Path.GetFileName(correctName)}.");
            }
            catch (Exception ex)
            {
                ++failed;
                Glamourer.Log.Error($"Failed to move invalid design file from {Path.GetFileName(name)}:\n{ex}");
            }
        }

        return failed;
    }

    /// <summary> Create new GUIDs until we have one that is not in use. </summary>
    private Guid CreateNewGuid()
    {
        while (true)
        {
            var guid = Guid.NewGuid();
            if (!Designs.Contains(guid))
                return guid;
        }
    }

    /// <summary>
    /// Try to add an external design to the list.
    /// Returns false if the design is already contained or if the identifier is already in use.
    /// The design is treated as newly created and invokes an event.
    /// </summary>
    private void Add(Design design, string? message)
    {
        if (Designs.Any(d => d == design || d.Identifier == design.Identifier))
            return;

        design.Index = Designs.Count;
        Designs.Add(design);
        if (!message.IsNullOrEmpty())
            Glamourer.Log.Debug(message);
        SaveService.ImmediateSave(design);
        DesignChanged.Invoke(new DesignChanged.Arguments(DesignChanged.Type.Created, design));
    }

    /// <summary> Split a given string into its folder path and its name, if <paramref name="handlePath"/> is true. </summary>
    private static (string Name, string? Path) ParseName(string name, bool handlePath)
    {
        var     actualName = name;
        string? path       = null;
        if (handlePath)
        {
            var slashPos = name.LastIndexOf('/');
            if (slashPos >= 0)
            {
                path       = name[..slashPos];
                actualName = slashPos >= name.Length - 1 ? "<Unnamed>" : name[(slashPos + 1)..];
            }
        }

        return (actualName, path);
    }
}
