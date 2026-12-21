using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using StoreManager.Core.Services;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>
/// Tela de ativação. Sem licença válida, o sistema não abre: mostra o código do computador
/// e pede o código de ativação. Os dados da loja nunca são apagados.
/// </summary>
public partial class ActivationWindow : DialogWindow
{
    private readonly LicenseService _license;

    /// <param name="renewing">true quando abriu pelas Configurações (licença ainda ativa, só trocando o código).</param>
    public ActivationWindow(LicenseService license, LicenseInfo info, bool renewing = false)
    {
        InitializeComponent();
        _license = license;
        ShowInTaskbar = !renewing;
        if (!renewing) Topmost = true;
        MachineText.Text = LicenseService.MachineCode;
        ReasonText.Text = License.Explain(info);
        if (renewing || info.Ok)
        {
            TitleText.Text = "Código de ativação";
            IconBack.Background = (Brush)FindResource("PrimarySoft");
            LockIcon.Symbol = Wpf.Ui.Controls.SymbolRegular.Key24;
            LockIcon.Foreground = (Brush)FindResource("PrimaryText");
        }
        else if (info.State == LicenseState.Missing)
            TitleText.Text = "Ativar o sistema";
        CloseButton.Content = renewing ? "Cancelar" : "Fechar o sistema";
        Loaded += (_, _) => KeyBox.Focus();
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(LicenseService.MachineCode);
            CopyText.Text = "Copiado!";
            CopyIcon.Symbol = Wpf.Ui.Controls.SymbolRegular.Checkmark24;
        }
        catch (System.Runtime.InteropServices.COMException) { }
    }

    private void OnActivate(object sender, RoutedEventArgs e)
    {
        var info = _license.Activate(KeyBox.Text);
        if (!info.Ok)
        {
            ShowNote(License.Explain(info), error: true);
            return;
        }
        DialogResult = true;
    }

    private void OnBackup(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Onde salvar a cópia dos dados?",
            FileName = $"loja-backup-{DateTime.Now:yyyy-MM-dd}.db",
            Filter = "Cópia da loja (*.db)|*.db"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Copy(AppPaths.Database, dialog.FileName, overwrite: true);
            ShowNote($"Cópia salva em {dialog.FileName}", error: false);
        }
        catch (IOException ex) { ShowNote(ex.Message, error: true); }
        catch (UnauthorizedAccessException ex) { ShowNote(ex.Message, error: true); }
    }

    private void ShowNote(string message, bool error)
    {
        MessageText.Text = message;
        NoteBox.Background = (Brush)FindResource(error ? "DangerSoft" : "SuccessSoft");
        NoteBox.BorderBrush = (Brush)FindResource(error ? "Danger" : "Success");
        NoteBox.Visibility = Visibility.Visible;
    }

    private void OnClose(object sender, RoutedEventArgs e) => DialogResult = false;
}
