using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MusicDownloader.Services;
using MusicDownloader.ViewModels;
using MusicDownloader.Views;

namespace MusicDownloader;

public partial class App : Application
{
    private LocalApiServer? _localApiServer;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var viewModel = new MainViewModel();
            desktop.MainWindow = new MainWindow
            {
                DataContext = viewModel,
            };

            // Lets the companion browser extension (browser-extension/) add a video by POSTing to
            // it, without needing filesystem or process-launch access from the browser.
            _localApiServer = new LocalApiServer(viewModel.AddFromExternalUrlAsync);
            _localApiServer.Start();
            desktop.ShutdownRequested += (_, _) => _localApiServer.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}