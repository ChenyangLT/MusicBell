using System.Windows;
using System.Windows.Input;
using MusicBell.App.Helpers;

namespace MusicBell.App.Dialogs;

/// <summary>设置页密码对话框：解锁 / 设置新密码 / 确认修改。</summary>
public partial class PasswordDialog : Window
{
    private readonly bool _verifyMode;
    private readonly bool _confirmMode;
    public string? Password { get; private set; }

    /// <param name="verifyMode">true = 输入并校验现有密码；false = 设置新密码</param>
    public PasswordDialog(string title, string hint, bool verifyMode, bool confirmMode)
    {
        InitializeComponent();
        _verifyMode = verifyMode;
        _confirmMode = confirmMode;
        TitleText.Text = title;
        HintText.Text = hint;
        FirstLabel.Text = verifyMode ? "设置页密码" : "新密码（至少 4 位）";
        ConfirmWrap.Visibility = (!verifyMode && confirmMode) ? Visibility.Visible : Visibility.Collapsed;
        OkBtn.Content = verifyMode ? "解锁" : "保存密码";
        Loaded += (_, _) => FirstBox.Focus();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var pwd = FirstBox.Password;
        if (_verifyMode)
        {
            if (!PasswordLock.Verify(pwd))
            {
                Err("密码不正确，再试一次");
                FirstBox.SelectAll();
                FirstBox.Focus();
                return;
            }
            Password = pwd;
            DialogResult = true;
            Close();
            return;
        }
        if (pwd.Length < 4)
        {
            Err("密码至少 4 位");
            FirstBox.Focus();
            return;
        }
        if (_confirmMode && pwd != ConfirmBox.Password)
        {
            Err("两次输入不一致");
            ConfirmBox.SelectAll();
            ConfirmBox.Focus();
            return;
        }
        Password = pwd;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Err(string message)
    {
        ErrText.Text = message;
        ErrText.Visibility = Visibility.Visible;
    }
}