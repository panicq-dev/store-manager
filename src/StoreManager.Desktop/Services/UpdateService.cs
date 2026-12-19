using Velopack;
using Velopack.Sources;

namespace StoreManager.Desktop.Services;

/// <summary>Atualização automática pelo Velopack, baixando dos Releases do GitHub.</summary>
public sealed class UpdateService(LocalSettingsStore settings)
{
    private UpdateInfo? _pending;
    private UpdateManager? _manager;

    public string CurrentVersion => Manager?.CurrentVersion?.ToString() ?? typeof(UpdateService).Assembly.GetName().Version?.ToString(3) ?? "dev";

    private UpdateManager? Manager
    {
        get
        {
            if (_manager is not null) return _manager;
            try
            {
                _manager = new UpdateManager(new GithubSource(settings.Current.UpdateUrl, null, false));
            }
            catch
            {
                _manager = null;
            }
            return _manager;
        }
    }

    /// <summary>Instalado via Velopack (em modo desenvolvimento não há atualização).</summary>
    public bool IsInstalled => Manager?.IsInstalled == true;

    public async Task<string?> CheckAsync()
    {
        if (!IsInstalled) return null;
        _pending = await Manager!.CheckForUpdatesAsync();
        if (_pending is null) return null;
        await Manager.DownloadUpdatesAsync(_pending);
        return _pending.TargetFullRelease.Version.ToString();
    }

    public void ApplyAndRestart()
    {
        if (_pending is not null) Manager?.ApplyUpdatesAndRestart(_pending);
    }
}
