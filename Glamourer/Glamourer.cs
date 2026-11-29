using Dalamud.Plugin;
using Glamourer.Api;
using Glamourer.Api.Api;
using Glamourer.Automation;
using Glamourer.Config;
using Glamourer.Designs;
using Glamourer.GameData;
using Glamourer.Gui;
using Glamourer.Interop;
using Glamourer.Interop.Penumbra;
using Glamourer.Services;
using Glamourer.State;
using Glamourer.Unlocks;
using Luna;
using Microsoft.Extensions.DependencyInjection;
using Penumbra.GameData.Actors;
using Penumbra.GameData.Interop;
using Penumbra.GameData.Structs;

namespace Glamourer;

public sealed class Glamourer : IPluginDefinition<Glamourer>, IAsyncDisposable
{
    private readonly PluginLoader<Glamourer> _loader;
    public static    MainLogger              Log      { get; private set; } = null!;
    public static    MessageService          Messager { get; private set; } = null!;
    public static    DynamisIpc              Dynamis  { get; private set; } = null!;

    public static ServiceManager CreateServiceManager(IDalamudPluginInterface pi, MainLogger log)
    {
        var services = new ServiceManager(log, log.PluginName)
            .AddDalamudServices(pi)
            .AddExistingService(log)
            .AddSingleton<ActorObjectManager>()
            .AddSingleton<MessageService>()
            .AddExistingService(TimeProvider.System)
            .AddSingleton(_ => new CutsceneResolver(PenumbraSubscriber.ResolveCutscene));
        services.AddIServices(typeof(EquipItem).Assembly);
        services.AddIServices(typeof(Glamourer).Assembly);
        services.AddIServices(typeof(IService).Assembly);
        services.AddScoped<IGlamourerApi>(p => p.GetRequiredService<GlamourerApi>());
        return services;
    }

    public static Task PreInitializeAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
        => Task.CompletedTask;

    public static Task InitializeLoggingAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        Log      = loader.Log;
        Messager = loader.Services.GetService<MessageService>();
        Dynamis  = loader.Services.GetService<DynamisIpc>();
        return Task.CompletedTask;
    }

    public static Task<IIntermediaryPlugin<Glamourer>> LaunchIntermediaryAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        return Task.FromResult<IIntermediaryPlugin<Glamourer>>(new NopIntermediary<Glamourer>(loader));
    }

    public static Task<Glamourer> LaunchPluginAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        return Task.FromResult(new Glamourer(loader));
    }

    public Task LoadGameDataAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var customize = loader.Services.GetService<CustomizeManager>();
        var npcs      = loader.Services.GetService<NpcCustomizeSet>();
        return Task.WhenAll(customize.Awaiter, npcs.Awaiter);
    }

    public Task CreateBackupsAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var backup = loader.Services.GetService<BackupService>();
        return backup.Awaiter;
    }

    public Task LoadAndMigrateConfigurationAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        return Task.FromResult(loader.Services.GetService<Configuration>());
    }

    public Task LoadPluginObjectsAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        _ = loader.Services.GetService<DesignManager>();
        cancel.ThrowIfCancellationRequested();
        _ = loader.Services.GetService<AutoDesignManager>();
        cancel.ThrowIfCancellationRequested();
        _ = loader.Services.GetService<FavoriteManager>();
        return Task.CompletedTask;
    }

    public async Task CreateGameInteropAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        foreach (var hook in loader.Services.GetServicesImplementing<IHookService>())
        {
            await hook.Awaiter.ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
        }

        loader.Services.GetService<VisorService>();
        cancel.ThrowIfCancellationRequested();
        loader.Services.GetService<WeaponService>();
        cancel.ThrowIfCancellationRequested();
        loader.Services.GetService<ScalingService>();
        cancel.ThrowIfCancellationRequested();
        loader.Services.GetService<StateListener>();
        cancel.ThrowIfCancellationRequested();
        loader.Services.EnsureRequiredServices(cancel);
    }

    public async Task CreateUiAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        _ = loader.Services.GetService<ImSharpDalamudContext>();
        cancel.ThrowIfCancellationRequested();
        await Task.WhenAll(loader.Services.GetServicesImplementing<IAwaitedService>().Select(s => s.Awaiter)).ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        _ = loader.Services.GetService<GlamourerWindowSystem>();
    }

    public Task CreateApiAsync(PluginLoader<Glamourer> loader, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        _ = loader.Services.GetService<CommandService>();
        cancel.ThrowIfCancellationRequested();
        _ = loader.Services.GetService<IpcProviders>();
        return Task.CompletedTask;
    }

    public Glamourer(PluginLoader<Glamourer> loader)
    {
        _loader = loader;
        _loader.Services.EnterScope();
    }

    public ValueTask DisposeAsync()
        => _loader.Services.ExitScope();
}
