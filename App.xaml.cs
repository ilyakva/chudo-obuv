using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;

namespace ChudoObuv
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // Русская культура: даты dd.MM.yyyy, десятичная запятая, рубли
            var ru = new CultureInfo("ru-RU");
            CultureInfo.DefaultThreadCurrentCulture = ru;
            CultureInfo.DefaultThreadCurrentUICulture = ru;
            Thread.CurrentThread.CurrentCulture = ru;
            Thread.CurrentThread.CurrentUICulture = ru;
            FrameworkElement.LanguageProperty.OverrideMetadata(
                typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(ru.IetfLanguageTag)));

            DispatcherUnhandledException += OnUnhandledException;

            base.OnStartup(e);
            new LoginWindow().Show();
        }

        private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show("Произошла ошибка:\n" + e.Exception.Message, "Чудо Обувь",
                MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
