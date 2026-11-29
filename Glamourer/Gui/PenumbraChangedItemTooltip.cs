using Glamourer.Designs;
using Glamourer.Events;
using Glamourer.Interop.Penumbra;
using Glamourer.Services;
using Glamourer.State;
using ImSharp;
using Luna;
using Penumbra.Api.Enums;
using Penumbra.GameData.Data;
using Penumbra.GameData.Enums;
using Penumbra.GameData.Interop;
using Penumbra.GameData.Structs;
using MouseButton = Penumbra.Api.Enums.MouseButton;

namespace Glamourer.Gui;

public sealed class PenumbraChangedItemTooltip : IDisposable, IRequiredService, IScopedService
{
    private readonly PenumbraUiService  _penumbra;
    private readonly StateManager       _stateManager;
    private readonly ItemManager        _items;
    private readonly ActorObjectManager _objects;
    private readonly CustomizeService   _customize;
    private readonly GPoseService       _gpose;

    private readonly EquipItem[] _lastItems = new EquipItem[EquipFlagExtensions.NumEquipFlags / 2 + BonusExtensions.AllFlags.Count];

    public IEnumerable<KeyValuePair<object, EquipItem>> LastItems
        => EquipSlotExtensions.EqdpSlots.Cast<object>().Append(EquipSlot.MainHand).Append(EquipSlot.OffHand)
            .Concat(BonusExtensions.AllFlags.Cast<object>()).Zip(_lastItems)
            .Select(p => new KeyValuePair<object, EquipItem>(p.First, p.Second));

    public ChangedItemType LastType    { get; private set; } = ChangedItemType.None;
    public uint            LastId      { get; private set; }
    public DateTime        LastTooltip { get; private set; } = DateTime.MinValue;
    public DateTime        LastClick   { get; private set; } = DateTime.MinValue;

    public PenumbraChangedItemTooltip(PenumbraSubscriber penumbra, StateManager stateManager, ItemManager items, ActorObjectManager objects,
        CustomizeService customize, GPoseService gpose)
    {
        _penumbra         =  penumbra.Ui;
        _stateManager     =  stateManager;
        _items            =  items;
        _objects          =  objects;
        _customize        =  customize;
        _gpose            =  gpose;
        _penumbra.Tooltip += OnPenumbraTooltip;
        _penumbra.Click   += OnPenumbraClick;
    }

    public void Dispose()
    {
        _penumbra.Tooltip -= OnPenumbraTooltip;
        _penumbra.Click   -= OnPenumbraClick;
    }

    public bool Player()
        => _objects.Player.Valid;

    public bool Player([NotNullWhen(true)] out ActorState? player)
    {
        var (identifier, data) = _objects.PlayerData;
        if (!data.Valid || !_stateManager.GetOrCreate(identifier, data.Objects[0], out player))
        {
            player = null;
            return false;
        }

        return true;
    }

    public void CreateTooltip(EquipItem item, string prefix, bool openTooltip)
    {
        if (!Player())
            return;

        var bonusSlot = item.Type.ToBonus();
        if (bonusSlot is not BonusItemFlag.Unknown)
        {
            // + 2 due to weapons.
            var glasses = _lastItems[bonusSlot.ToSlot() + 2];
            using (openTooltip ? Im.Tooltip.Begin() : default)
            {
                Im.Text($"{prefix}Right-Click to apply to current actor.");
                if (glasses.Valid)
                    Im.Text($"{prefix}Control + Right-Click to re-apply {glasses.Name} to current actor.");
            }

            return;
        }

        var slot = item.Type.ToSlot();
        var last = _lastItems[slot.ToIndex()];
        switch (slot)
        {
            case EquipSlot.MainHand when !CanApplyWeapon(EquipSlot.MainHand, item):
            case EquipSlot.OffHand when !CanApplyWeapon(EquipSlot.OffHand,   item):
                break;
            case EquipSlot.RFinger:
                using (openTooltip ? Im.Tooltip.Begin() : default)
                {
                    Im.Text($"{prefix}Right-Click to apply to current actor (Right Finger).");
                    Im.Text($"{prefix}Shift + Right-Click to apply to current actor (Left Finger).");
                    if (last.Valid)
                        Im.Text(
                            $"{prefix}Control + Right-Click to re-apply {last.Name} to current actor (Right Finger).");

                    var last2 = _lastItems[EquipSlot.LFinger.ToIndex()];
                    if (last2.Valid)
                        Im.Text(
                            $"{prefix}Shift + Control + Right-Click to re-apply {last2.Name} to current actor (Left Finger).");
                }

                break;
            default:
                using (openTooltip ? Im.Tooltip.Begin() : default)
                {
                    Im.Text($"{prefix}Right-Click to apply to current actor.");
                    if (last.Valid)
                        Im.Text($"{prefix}Control + Right-Click to re-apply {last.Name} to current actor.");
                }

                break;
        }
    }

    public void ApplyItem(ActorState state, EquipItem item, bool ignoreCtrl)
    {
        if (item.Type.IsBonus())
        {
            var bonusSlot = item.Type.ToBonus();
            if (bonusSlot is not BonusItemFlag.Unknown)
            {
                // + 2 due to weapons.
                var glasses = _lastItems[bonusSlot.ToSlot() + 2];
                if (!ignoreCtrl && Im.Io.KeyControl && glasses.Valid)
                {
                    Glamourer.Log.Debug($"Re-Applying {glasses.Name} to {bonusSlot.ToName()}.");
                    SetLastItem(bonusSlot, default, state);
                    _stateManager.ChangeBonusItem(state, bonusSlot, glasses, ApplySettings.Manual);
                }
                else
                {
                    Glamourer.Log.Debug($"Applying {item.Name} to {bonusSlot.ToName()}.");
                    SetLastItem(bonusSlot, item, state);
                    _stateManager.ChangeBonusItem(state, bonusSlot, item, ApplySettings.Manual);
                }

                return;
            }
        }

        var slot = item.Type.ToSlot();
        var last = _lastItems[slot.ToIndex()];
        switch (slot)
        {
            case EquipSlot.MainHand when !CanApplyWeapon(EquipSlot.MainHand, item):
            case EquipSlot.OffHand when !CanApplyWeapon(EquipSlot.OffHand,   item):
                break;
            case EquipSlot.RFinger:
                switch (!ignoreCtrl && Im.Io.KeyControl, Im.Io.KeyShift)
                {
                    case (false, false):
                        Glamourer.Log.Debug($"Applying {item.Name} to Right Finger.");
                        SetLastItem(EquipSlot.RFinger, item, state);
                        _stateManager.ChangeItem(state, EquipSlot.RFinger, item, ApplySettings.Manual);
                        break;
                    case (false, true):
                        Glamourer.Log.Debug($"Applying {item.Name} to Left Finger.");
                        SetLastItem(EquipSlot.LFinger, item, state);
                        _stateManager.ChangeItem(state, EquipSlot.LFinger, item, ApplySettings.Manual);
                        break;
                    case (true, false) when last.Valid:
                        Glamourer.Log.Debug($"Re-Applying {last.Name} to Right Finger.");
                        SetLastItem(EquipSlot.RFinger, default, state);
                        _stateManager.ChangeItem(state, EquipSlot.RFinger, last, ApplySettings.Manual);
                        break;
                    case (true, true) when _lastItems[EquipSlot.LFinger.ToIndex()] is { Valid: true} last2:
                        Glamourer.Log.Debug($"Re-Applying {last2.Name} to Left Finger.");
                        SetLastItem(EquipSlot.LFinger, default, state);
                        _stateManager.ChangeItem(state, EquipSlot.LFinger, last2, ApplySettings.Manual);
                        break;
                }

                return;
            default:
                if (!ignoreCtrl && Im.Io.KeyControl && last.Valid)
                {
                    Glamourer.Log.Debug($"Re-Applying {last.Name} to {slot.ToName()}.");
                    SetLastItem(slot, default, state);
                    _stateManager.ChangeItem(state, slot, last, ApplySettings.Manual);
                }
                else
                {
                    Glamourer.Log.Debug($"Applying {item.Name} to {slot.ToName()}.");
                    SetLastItem(slot, item, state);
                    _stateManager.ChangeItem(state, slot, item, ApplySettings.Manual);
                }

                return;
        }
    }

    private void OnPenumbraTooltip(ChangedItemType type, uint id)
    {
        LastType    = type;
        LastId      = id;
        LastTooltip = DateTime.UtcNow;
        if (!Player())
            return;

        switch (type)
        {
            case ChangedItemType.ItemOffhand:
            case ChangedItemType.Item:
            {
                if (!_items.ItemData.TryGetValue(id, type is ChangedItemType.Item ? EquipSlot.MainHand : EquipSlot.OffHand, out var item))
                    return;

                CreateTooltip(item, "[Glamourer] ", false);
                return;
            }
            case ChangedItemType.CustomArmor:
            {
                var (model, variant, slot) = IdentifiedItem.Split(id);
                var item = _items.Identify(slot.ToSlot(), model, variant);
                if (item.Valid)
                    CreateTooltip(item, "[Glamourer] ", false);
                return;
            }
            case ChangedItemType.Customization:
            {
                var (race, gender, index, value) = IdentifiedCustomization.Split(id);
                if (!_objects.Player.Model.IsHuman)
                    return;

                var customize = _objects.Player.Model.GetCustomize();
                if (CheckGenderRace(customize, race, gender) && VerifyValue(customize, index, value))
                    Im.Text("[Glamourer] Right-Click to apply to current actor."u8);

                return;
            }
        }
    }

    private bool CanApplyWeapon(EquipSlot slot, EquipItem item)
    {
        if (_gpose.InGPose && slot is EquipSlot.MainHand)
            return true;

        var main     = _objects.Player.GetMainhand();
        var mainItem = _items.Identify(EquipSlot.MainHand, main.Skeleton, main.Weapon, main.Variant);
        if (slot is EquipSlot.MainHand)
            return item.Type.IsCompatible(mainItem.Type);

        return item.Type.IsCompatible(mainItem.Type.ValidOffhand());
    }

    private void OnPenumbraClick(MouseButton button, ChangedItemType type, uint id)
    {
        LastClick = DateTime.UtcNow;
        if (button is not MouseButton.Right)
            return;

        if (!Player(out var state))
            return;

        switch (type)
        {
            case ChangedItemType.Item:
            case ChangedItemType.ItemOffhand:
            {
                if (!_items.ItemData.TryGetValue(id, type is ChangedItemType.Item ? EquipSlot.MainHand : EquipSlot.OffHand, out var item))
                    return;

                ApplyItem(state, item, false);
                return;
            }
            case ChangedItemType.CustomArmor:
            {
                var (model, variant, slot) = IdentifiedItem.Split(id);
                var item = _items.Identify(slot.ToSlot(), model, variant);
                if (item.Valid)
                    ApplyItem(state, item, false);
                return;
            }
            case ChangedItemType.Customization:
            {
                var (race, gender, index, value) = IdentifiedCustomization.Split(id);
                var customize = state.ModelData.Customize;
                if (CheckGenderRace(customize, race, gender) && VerifyValue(customize, index, value))
                    _stateManager.ChangeCustomize(state, index, value, ApplySettings.Manual);
                return;
            }
        }
    }

    private void SetLastItem(EquipSlot slot, EquipItem item, ActorState state)
    {
        ref var last = ref _lastItems[slot.ToIndex()];
        if (!item.Valid)
        {
            last = default;
        }
        else
        {
            var oldItem = state.ModelData.Item(slot);
            if (oldItem.Id != item.Id)
                last = oldItem;
        }
    }

    private void SetLastItem(BonusItemFlag slot, EquipItem item, ActorState state)
    {
        ref var last = ref _lastItems[slot.ToSlot() + 2];
        if (!item.Valid)
        {
            last = default;
        }
        else
        {
            var oldItem = state.ModelData.BonusItem(slot);
            if (oldItem.Id != item.Id)
                last = oldItem;
        }
    }

    private static bool CheckGenderRace(in CustomizeArray customize, ModelRace race, Gender gender)
    {
        if (race is ModelRace.Unknown && gender is Gender.Unknown)
            return true;
        if (gender != customize.Gender)
            return false;
        if (race.ToRace() != customize.Race)
            return false;
        if (race is ModelRace.Highlander && customize.Clan is not SubRace.Highlander)
            return false;

        return true;
    }

    private bool VerifyValue(in CustomizeArray customize, CustomizeIndex index, CustomizeValue value)
        => _customize.IsCustomizationValid(customize.Clan, customize.Gender, customize.Face, index, value);
}
