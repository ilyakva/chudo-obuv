using System;
using System.Windows;

namespace ChudoObuv
{
    public partial class LoginWindow : Window
    {
        public LoginWindow()
        {
            InitializeComponent();
            Loaded += (s, e) => LoginBox.Focus();
        }

        private void LoginBtn_Click(object sender, RoutedEventArgs e)
        {
            DoLogin();
        }

        private void GuestBtn_Click(object sender, RoutedEventArgs e)
        {
            Session.Logout();   // гость: пользователя нет
            OpenMain();
        }

        private void DoLogin()
        {
            ErrorText.Text = string.Empty;
            string login = LoginBox.Text.Trim();
            if (login.Length == 0)
            {
                ErrorText.Text = "Введите логин.";
                return;
            }

            AppUser user;
            try
            {
                user = Db.FindUser(login);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось подключиться к базе данных.\n\n" + ex.Message +
                    "\n\nПроверьте, что база ChudoObuv создана, а строка подключения в файле connection.txt верна.",
                    "Чудо Обувь", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (user == null)
            {
                ErrorText.Text = "Пользователь с таким логином не найден.";
                return;
            }

            Session.Logout();
            Session.User = user;
            OpenMain();
        }

        private void OpenMain()
        {
            var main = new MainWindow();
            main.Show();
            Close();
        }
    }
}
