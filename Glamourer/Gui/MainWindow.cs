using Dalamud.Interface.Windowing;
using Glamourer.Config;
using Glamourer.Interop.Penumbra;
using ImSharp;
using Luna;
using Window = Luna.Window;

namespace Glamourer.Gui;

public sealed class MainWindow : Window, IDisposable
{
    private readonly Configuration      _config;
    private readonly PenumbraSubscriber _penumbra;
    private readonly DesignQuickBar     _quickBar;
    private readonly MainTabBar         _mainTabBar;
    private readonly NavigationService  _navigation;
    private readonly IPluginLoader      _loader;
    private          bool               _ignorePenumbra;

    public MainWindow(Configuration config, PenumbraSubscriber penumbra, MainTabBar mainTabBar, DesignQuickBar quickBar,
        NavigationService navigation, IPluginLoader loader)
        : base("###GlamourerMainWindow")
    {
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(700,  675),
            MaximumSize = new Vector2(3840, 2160),
        };
        _mainTabBar = mainTabBar;
        _quickBar   = quickBar;
        _navigation = navigation;
        _loader     = loader;
        _config     = config;
        _penumbra   = penumbra;
        _mainTabBar = mainTabBar;
        IsOpen      = _config.OpenWindowAtStart;

        _loader.PluginInterface.UiBuilder.DisableGposeUiHide = true;

        OnIncognitoChanged(_config.Ephemeral.IncognitoMode, false);
        _config.Ephemeral.IncognitoChanged += OnIncognitoChanged;
        _penumbra.Ui.DrawSettingsSection   += _mainTabBar.Settings.DrawPenumbraIntegrationSettings;
        _navigation.ToggleMainWindow       += SetOpen;
    }

    private void OnIncognitoChanged(bool newValue, bool _)
        => WindowName = _loader.GetWindowLabel("GlamourerMainWindow", newValue ? "Incognito Mode" : null);

    public override void OnOpen()
        => _navigation.InvokeMainWindowOpened();

    public override void PreDraw()
    {
        Flags = _config.Ephemeral.LockMainWindow
            ? Flags | WindowFlags.NoMove | WindowFlags.NoResize
            : Flags & ~(WindowFlags.NoMove | WindowFlags.NoResize);
    }

    private void SetOpen(bool? value)
        => IsOpen = value ?? !IsOpen;

    public void Dispose()
    {
        _config.Ephemeral.IncognitoChanged -= OnIncognitoChanged;
        _penumbra.Ui.DrawSettingsSection   -= _mainTabBar.Settings.DrawPenumbraIntegrationSettings;
        _navigation.ToggleMainWindow       -= SetOpen;
    }

    public override void Draw()
    {
        var yPos = Im.Cursor.Y;
        if (!_penumbra.Available && !_ignorePenumbra)
        {
            if (_penumbra.CurrentMajorVersion is 0)
                DrawProblemWindow(
                    "Could not attach to Penumbra. Please make sure Penumbra is installed and running.\n\nPenumbra is required for Glamourer to work properly."u8);
            else if (_penumbra is { MatchesVersions: true, InitializationFailure: not AdapterVersionMismatchException })
                DrawProblemWindow(
                    $"You are currently not attached to Penumbra, seemingly by manually detaching from it.\n\nPenumbra's last API Version was {_penumbra.CurrentMajorVersion}.{_penumbra.CurrentMinorVersion}.\n\nPenumbra is required for Glamourer to work properly.");
            else if (!_penumbra.MatchesVersions)
                DrawProblemWindow(
                    $"Attaching to Penumbra failed.\n\nPenumbra's API Version was {_penumbra.CurrentMajorVersion}.{_penumbra.CurrentMinorVersion}, but Glamourer requires a version of {_penumbra.RequiredMajorVersion}.{_penumbra.RequiredMinorVersion}, where the major version has to match exactly, and the minor version has to be greater or equal.\nYou may need to update Penumbra or enable Testing Builds for it for this version of Glamourer.\n\nPenumbra is required for Glamourer to work properly.");
            else if (_penumbra.InitializationFailure is AdapterVersionMismatchException ex)
                DrawProblemWindow(
                    $"Attaching to Penumbra failed.\n\nPenumbras API has a {ex.AdapterName} of version {ex.ActualMajor}.{ex.ActualMinor}, but version {ex.RequiredMajor}.{ex.MinimumMinor}+ is required.\nYou may need to update Penumbra or enable Testing Builds for it for this version of Glamourer.\n\nPenumbra is required for Glamourer to work properly.");
        }
        else
        {
            _mainTabBar.Draw();
            if (_config.ShowQuickBarInTabs)
                _quickBar.DrawAtEnd(yPos, true);
        }
    }

    private void DrawProblemWindow(Utf8StringHandler<TextStringHandlerBuffer> text)
    {
        using var color = ImGuiColor.Text.Push(Colors.SelectedRed);
        Im.Line.New();
        Im.Line.New();
        Im.TextWrapped(text);
        color.Pop();

        Im.Line.New();
        if (ImEx.Button("Try Attaching Again"u8))
            _penumbra.Reattach();

        var ignoreAllowed = _config.DeleteDesignModifier.IsActive();
        Im.Line.Same();
        if (ImEx.Button("Ignore Penumbra This Time"u8, default,
                $"Some functionality, like automation or retaining state, will not work correctly without Penumbra.\n\nIgnore this at your own risk!{(ignoreAllowed ? string.Empty : $"\n\nHold {_config.DeleteDesignModifier} while clicking to enable this button.")}",
                !ignoreAllowed))
            _ignorePenumbra = true;

        Im.Line.New();
        Im.Line.New();
        SupportButton.Discord(Glamourer.Messager, 0);
        Im.Line.Same();
        Im.Line.New();
        Im.Line.New();
    }
}
