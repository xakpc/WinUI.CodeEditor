using Microsoft.UI.Xaml;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Xakpc.WinUI.CodeEditor.Playground
{
    /// <summary>
    /// Provides application-specific behavior to supplement the default Application class.
    /// </summary>
    public partial class App : Application
    {
        private Window? _window;

        /// <summary>
        /// Initializes the singleton application object.  This is the first line of authored code
        /// executed, and as such is the logical equivalent of main() or WinMain().
        /// </summary>
        public App()
        {
#if EDITOR_PERF
            UnhandledException += (_, args) => LogFailure(args.Message, args.Exception);
#endif
            InitializeComponent();
        }

#if EDITOR_PERF
        internal void CloseWindow() => _window?.Close();

        private static void LogFailure(string message, Exception? ex)
        {
            string report = Path.Combine(Path.GetTempPath(), $"editor-perf-{Environment.ProcessId}.txt");
            File.AppendAllText(report, $"{message}\n{ex}\nFAIL\n");
        }
#endif

        /// <summary>
        /// Invoked when the application is launched.
        /// </summary>
        /// <param name="args">Details about the launch request and process.</param>
        protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
        {
#if EDITOR_PERF
            try
            {
                OpenWindow();
            }
            catch (Exception ex)
            {
                LogFailure("Startup", ex);
                throw;
            }
#else
            OpenWindow();
#endif
        }

        private void OpenWindow()
        {
            _window = new MainWindow();
            _window.Activate();
        }
    }
}
