using System.Globalization;
using System.IO;
using Microsoft.Win32;
using StoreManager.Core.Services;

namespace StoreManager.Desktop.Services;

/// <summary>
/// Licença deste computador: guarda o código de ativação, confere o vencimento e lembra o maior horário
/// em que o app rodou (para pegar relógio atrasado de propósito).
/// </summary>
public sealed class LicenseService(StoreService store)
{
    private const string SeenKey = "lic.seen";
    private static string KeyFile => Path.Combine(AppPaths.Folder, "licenca.txt");
    private static string SeenFile => Path.Combine(AppPaths.Folder, ".uso");

    /// <summary>Sem chave pública no app, a licença fica desligada (só em versões de desenvolvimento).</summary>
    public static bool Enabled => LicenseKey.PublicKey.Length > 0;

    private static string? _machine;
    /// <summary>Código deste computador, para mandar ao dono e receber o código de ativação.</summary>
    public static string MachineCode => _machine ??= License.MachineCode(MachineId());

    public LicenseInfo Current()
    {
        if (!Enabled) return new LicenseInfo(LicenseState.Valid, Expires: null, DaysLeft: int.MaxValue);
        var key = File.Exists(KeyFile) ? File.ReadAllText(KeyFile) : null;
        return License.Check(key, LicenseKey.PublicKey, MachineCode, DateTime.Now, LastSeen());
    }

    /// <summary>Código de ativação guardado neste computador (o servidor do WhatsApp confere antes de cadastrar um número).</summary>
    public static string StoredKey => File.Exists(KeyFile) ? File.ReadAllText(KeyFile) : string.Empty;

    /// <summary>Confere o código digitado e, se servir, guarda.</summary>
    public LicenseInfo Activate(string key)
    {
        var info = License.Check(key, LicenseKey.PublicKey, MachineCode, DateTime.Now, LastSeen());
        if (info.Ok)
        {
            Directory.CreateDirectory(AppPaths.Folder);
            File.WriteAllText(KeyFile, key.Trim());
            Touch();
        }
        return info;
    }

    /// <summary>Anota que o app rodou agora (só avança, nunca volta).</summary>
    public void Touch()
    {
        var now = DateTime.Now;
        if (LastSeen() is { } seen && seen >= now) return;
        var text = now.ToString("O", CultureInfo.InvariantCulture);
        try
        {
            Directory.CreateDirectory(AppPaths.Folder);
            // Arquivo oculto não aceita WriteAllText: tira o atributo, grava e oculta de novo.
            if (File.Exists(SeenFile)) File.SetAttributes(SeenFile, FileAttributes.Normal);
            File.WriteAllText(SeenFile, text);
            File.SetAttributes(SeenFile, FileAttributes.Hidden);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        store.SetSetting(SeenKey, text);
    }

    private DateTime? LastSeen()
    {
        DateTime? best = null;
        foreach (var text in new[] { File.Exists(SeenFile) ? SafeRead(SeenFile) : null, store.GetSetting(SeenKey) })
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) && (best is null || d > best))
                best = d;
        return best;
    }

    private static string? SafeRead(string path)
    {
        try { return File.ReadAllText(path); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>Identificador do Windows (MachineGuid). Muda só se o Windows for reinstalado.</summary>
    private static string MachineId()
    {
        try
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            if (key?.GetValue("MachineGuid") is string guid && guid.Length > 0) return guid;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return Environment.MachineName;
    }
}
