using System;
using System.Windows;
using System.Windows.Threading;
using TranscodeStudio.Services;
using Localization = TranscodeStudio.Services.Localization;

namespace TranscodeStudio
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            Localization.Initialize();

            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
            {
                var ex = args.ExceptionObject as Exception;
                if (ex != null)
                    ShowFatal(ex);
            };

            DispatcherUnhandledException += (sender, args) =>
            {
                ShowFatal(args.Exception);
                args.Handled = true;
            };

            base.OnStartup(e);
        }

        private static void ShowFatal(Exception ex)
        {
            try
            {
                MessageBox.Show(
                    ex.ToString(),
                    "Transcode Studio",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch
            {
                // 连消息框都弹不出来就算了
            }
        }
    }
}
