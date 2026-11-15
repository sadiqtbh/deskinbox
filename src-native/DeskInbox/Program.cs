using System.IO.Pipes;
using System.Text;
using DeskInbox.Core;

namespace DeskInbox;

internal static class Program
{
    private const string MutexName = @"Local\DeskInbox_SingleInstance_Mutex_v2";
    private const string PipeName = "DeskInbox_SingleInstance_Pipe_v2";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        using var mutex = new Mutex(true, MutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            SignalExistingInstance(args);
            return;
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appDataDir = Path.Combine(localAppData, "DeskInbox");
        Directory.CreateDirectory(appDataDir);

        var dbPath = Path.Combine(appDataDir, "deskinbox.db");
        using var repo = new InboxRepository(dbPath);
        repo.EnsureSeededOnFirstRun();

        bool startMinimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        using var mainForm = new MainForm(repo, appDataDir, startMinimized);

        // Start IPC listener for single-instance focus & toast arguments
        StartPipeServer(mainForm);

        Application.Run(mainForm);
    }

    private static void SignalExistingInstance(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(1500);
            var msg = args.Length > 0 ? string.Join(" ", args) : "FOCUS";
            var bytes = Encoding.UTF8.GetBytes(msg);
            client.Write(bytes, 0, bytes.Length);
        }
        catch
        {
            // Ignore if existing instance is closing
        }
    }

    private static void StartPipeServer(MainForm form)
    {
        Task.Run(async () =>
        {
            while (!form.IsDisposed)
            {
                try
                {
                    using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync();
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var message = await reader.ReadToEndAsync();
                    if (message.Contains("action=", StringComparison.OrdinalIgnoreCase))
                    {
                        form.HandleToastActivation(message, "");
                    }
                    else
                    {
                        form.ShowAndActivateMainWindow();
                    }
                }
                catch
                {
                    await Task.Delay(250);
                }
            }
        });
    }
}
