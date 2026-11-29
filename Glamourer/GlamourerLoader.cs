using Dalamud.Plugin;
using JetBrains.Annotations;
using Luna;

namespace Glamourer;

[UsedImplicitly]
public class GlamourerLoader(IDalamudPluginInterface pluginInterface)
    : PluginLoader<Glamourer>(pluginInterface, "Glamourer")
{ }
