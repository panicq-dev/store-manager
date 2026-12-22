using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using StoreManager.Core.Services.WhatsApp;
using StoreManager.Desktop.Services;

namespace StoreManager.Desktop.Views.Dialogs;

/// <summary>Conversas do WhatsApp: a loja acompanha o robô, assume quando quiser e devolve depois.</summary>
public partial class WhatsAppChatsDialog : DialogWindow
{
    private readonly WhatsAppService _wa;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(4) };
    private string? _customer;
    private bool _human, _busy, _filling, _offline;
    private long _lastLine;

    public WhatsAppChatsDialog(WhatsAppService wa)
    {
        InitializeComponent();
        _wa = wa;
        _timer.Tick += async (_, _) => await ReloadAsync();
        wa.Synced += OnSynced;
        Loaded += async (_, _) => { _timer.Start(); await ReloadAsync(); };
        Closed += (_, _) => { _timer.Stop(); wa.Synced -= OnSynced; };
    }

    private async void OnSynced() => await ReloadAsync();

    private async Task ReloadAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var chats = await _wa.Client.ChatsAsync();
            EmptyText.Visibility = chats.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _filling = true;
            ChatList.ItemsSource = chats;
            ChatList.SelectedItem = chats.FirstOrDefault(c => c.Cliente == _customer);
            _filling = false;
            if (_customer is { } customer)
            {
                var talk = await _wa.Client.TalkAsync(customer);
                if (customer == _customer) Show(talk);
            }
            if (_offline) ShowError(null); // o erro de um envio fica até a próxima ação
            _offline = false;
        }
        catch (Exception ex)
        {
            _offline = true;
            ShowError(ex is WhatsAppException ? ex.Message : "Não consegui abrir as conversas: " + ex.Message);
        }
        finally
        {
            _filling = false;
            _busy = false;
        }
    }

    private void Show(WaTalk talk)
    {
        _human = talk.Humano;
        StateText.Text = _human ? "Você está atendendo. O robô está em silêncio." : "O robô está atendendo.";
        TakeButton.Content = _human ? "Devolver ao robô" : "Assumir conversa";
        TakeButton.Visibility = ReplyBar.Visibility = Visibility.Visible;
        var last = talk.Falas.LastOrDefault()?.Id ?? 0;
        if (last == _lastLine) return; // nada novo: não mexe na rolagem de quem está lendo
        _lastLine = last;
        LineList.ItemsSource = talk.Falas;
        Scroll.UpdateLayout();
        Scroll.ScrollToEnd();
    }

    private async void OnPick(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || ChatList.SelectedItem is not WaChat chat || chat.Cliente == _customer) return;
        _customer = chat.Cliente;
        _lastLine = -1;
        LineList.ItemsSource = null;
        ReplyBox.Clear();
        NameText.Text = chat.Name;
        StateText.Text = chat.PhoneLabel;
        await RunAsync(_ => Task.CompletedTask);
    }

    private async void OnTake(object sender, RoutedEventArgs e)
    {
        var human = !_human;
        await RunAsync(customer => _wa.Client.TakeOverAsync(customer, human));
        if (human) ReplyBox.Focus();
    }

    private async void OnSend(object sender, RoutedEventArgs e) => await SendAsync();

    private async void OnReplyKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await SendAsync();
    }

    private async Task SendAsync()
    {
        var text = ReplyBox.Text.Trim();
        if (text.Length == 0 || !SendButton.IsEnabled) return;
        var sent = _customer;
        if (await RunAsync(customer => _wa.Client.ReplyAsync(customer, text)) && sent == _customer) ReplyBox.Clear();
        ReplyBox.Focus();
    }

    /// <summary>Faz a ação na conversa aberta e mostra o resultado. Se falhar, o texto digitado continua na caixa.</summary>
    private async Task<bool> RunAsync(Func<string, Task> action)
    {
        if (_customer is not { } customer) return false;
        ChatList.IsEnabled = SendButton.IsEnabled = TakeButton.IsEnabled = ReplyBox.IsEnabled = false;
        try
        {
            await action(customer);
            ShowError(null);
        }
        catch (Exception ex)
        {
            ShowError(ex is WhatsAppException ? ex.Message : "Não deu certo: " + ex.Message);
            return false;
        }
        finally
        {
            ChatList.IsEnabled = SendButton.IsEnabled = TakeButton.IsEnabled = ReplyBox.IsEnabled = true;
        }
        while (_busy) await Task.Delay(50);
        await ReloadAsync(); // fora do try: se só a atualização falhar, a mensagem já foi e não deve ser mandada de novo
        return true;
    }

    private void ShowError(string? text)
    {
        ErrorText.Text = text;
        ErrorText.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        if (text is not null && _customer is null) StateText.Text = text;
    }

    private void OnClose(object sender, RoutedEventArgs e) => DialogResult = false;
}
