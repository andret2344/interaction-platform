using Avalonia.Controls;
using Avalonia.Layout;
using YoursRemotely.Core;
using static YoursRemotely.Desktop.Views.Design;

namespace YoursRemotely.Desktop.Views;

internal sealed partial class ShellWindow
{
    private Button ActionButton(string title, Func<Task> action, string style = "primary")
    {
        Button button = null!;
        button = _ui.Button(title, () => _host.Run(async () =>
        {
            if (!button.IsEnabled) return;
            button.IsEnabled = false;
            _host.Alert(null);
            try { await action(); }
            finally { button.IsEnabled = true; }
        }), style);
        return button;
    }

    private Control Recovery()
    {
        var email = new TextBox { MaxLength = 254 };
        var code = new TextBox { MaxLength = 20, PasswordChar = '●' };
        var next = new TextBox { PasswordChar = '●', MaxLength = 128,
            PlaceholderText = L("At least 12 characters", "Co najmniej 12 znaków") };
        var step = new ContentControl();
        var request = ActionButton(L("Send recovery code", "Wyślij kod"), async () =>
        {
            using var api = new DeviceApi(ServiceOrigin.Authority);
            var address = email.Text?.Trim() ?? "";
            await api.RecoverAsync(address);
            if (_host.Device != null || _host.Exiting) return;
            email.Text = address;
            email.IsReadOnly = true;
            step.Content = Stack(12,
                _ui.Note(L("If this address is verified, check your email for a 20-character code. It lasts up to 15 minutes. A repeat request keeps the same code and expiry.",
                    "Jeśli adres jest potwierdzony, sprawdź pocztę. Kod ma 20 znaków i jest ważny do 15 minut. Ponowna prośba nie zmienia kodu ani terminu ważności.")),
                _ui.Field(L("Recovery code", "Kod odzyskiwania"), code),
                _ui.Field(L("New password", "Nowe hasło"), next),
                _ui.Note(L("This signs out all devices and cancels existing access and links.",
                    "Wylogujesz wszystkie urządzenia oraz cofniesz uprawnienia i linki.")),
                ActionButton(L("Reset password", "Zmień hasło"), async () =>
                {
                    if (_host.Device != null || _host.Exiting) return;
                    using var service = new DeviceApi(ServiceOrigin.Authority);
                    var secret = next.Text ?? "";
                    next.Clear();
                    await service.ResetAsync(address, code.Text?.Trim() ?? "", secret);
                    code.Clear();
                    if (_host.Device != null || _host.Exiting) return;
                    Navigate("home");
                    _host.Alert(L("Password reset. Sign in with your new password.", "Hasło zmienione. Zaloguj się nowym hasłem."));
                }),
                _ui.Button(L("Start again", "Zacznij od nowa"), () => _body.Content = Recovery(), "flat"));
        });
        step.Content = request;
        var card = _ui.Card(Stack(12, _ui.Title(L("Recover access", "Odzyskaj dostęp")),
            _ui.Note(L("Use the email address verified in your account.", "Podaj adres potwierdzony na Twoim koncie.")),
            _ui.Field(L("Email address", "Adres e-mail"), email), step,
            _ui.Button(L("Back to sign in", "Wróć do logowania"), () => Navigate("home"), "flat")));
        card.MaxWidth = 480;
        card.HorizontalAlignment = HorizontalAlignment.Center;
        return card;
    }

    private Control AccountSecurity(Enrollment device)
    {
        var email = new ContentControl();
        var logout = new ContentControl();

        Control EditEmail()
        {
            var address = new TextBox { MaxLength = 254 };
            var password = new TextBox { MaxLength = 128, PasswordChar = '●' };
            return Stack(10, _ui.Field(L("Email address", "Adres e-mail"), address),
                _ui.Field(L("Current password", "Obecne hasło"), password),
                Row(10, ActionButton(L("Send code", "Wyślij kod"), async () =>
                {
                    var secret = password.Text ?? "";
                    password.Clear();
                    await _host.ApiFor(device).RequestEmailAsync(device, address.Text?.Trim() ?? "", secret);
                    await LoadState();
                }), ActionButton(L("Cancel", "Anuluj"), LoadState, "flat")));
        }

        async Task LoadState()
        {
            var status = await _host.ApiFor(device).EmailAsync(device);
            if (device != _host.Device) return;
            var section = Stack(8);
            if (status.Verified) section.Children.Add(_ui.Badge(L("Email verified", "Adres potwierdzony"), _ui.Success));
            if (status.Pending)
            {
                var code = new TextBox { MaxLength = 16, PasswordChar = '●' };
                section.Children.Add(_ui.Note(L("Look for a 16-character code in your email. It expires in 15 minutes.",
                    "Sprawdź pocztę. Kod ma 16 znaków i jest ważny przez 15 minut.")));
                section.Children.Add(_ui.Field(L("Verification code", "Kod weryfikacyjny"), code));
                section.Children.Add(ActionButton(L("Verify email", "Potwierdź adres"), async () =>
                {
                    await _host.ApiFor(device).VerifyEmailAsync(device, code.Text?.Trim() ?? "");
                    code.Clear();
                    await LoadState();
                }));
            }
            else if (!status.Verified)
                section.Children.Add(_ui.Note(L("Add an email to recover your account if you forget your password.",
                    "Dodaj adres, aby odzyskać dostęp, gdy zapomnisz hasła.")));
            section.Children.Add(_ui.Button(status.Pending ? L("Change address or resend", "Zmień adres lub wyślij ponownie") :
                status.Verified ? L("Change email", "Zmień adres") : L("Add email", "Dodaj e-mail"),
                () => email.Content = EditEmail(), "accent"));
            email.Content = section;
        }

        async Task TryLoad()
        {
            try { await LoadState(); }
            catch (Exception)
            {
                email.Content = ActionButton(L("Check recovery email", "Sprawdź e-mail do odzyskiwania"), LoadState, "accent");
            }
        }

        _ = TryLoad();
        var signOut = _ui.Button(L("Sign out everywhere", "Wyloguj ze wszystkich urządzeń"), () =>
        {
            var password = new TextBox { MaxLength = 128, PasswordChar = '●' };
            logout.Content = Stack(10,
                _ui.Note(L("This stops interactions, signs out every browser and computer, and revokes existing links and permissions.",
                    "Zatrzymasz interakcje, wylogujesz wszystkie przeglądarki i komputery oraz cofniesz linki i uprawnienia.")),
                _ui.Field(L("Current password", "Obecne hasło"), password),
                Row(10, ActionButton(L("Confirm", "Potwierdź"), async () =>
                {
                    var secret = password.Text ?? "";
                    password.Clear();
                    await _host.ApiFor(device).LogoutAllAsync(device, secret);
                    if (device == _host.Device) await _host.Disconnect(false);
                }, "danger"), _ui.Button(L("Cancel", "Anuluj"), () => logout.Content = null, "flat")));
        }, "stop");
        return _ui.Card(Stack(10, _ui.Title(L("Account security", "Bezpieczeństwo konta"), 18), email, signOut, logout));
    }
}
