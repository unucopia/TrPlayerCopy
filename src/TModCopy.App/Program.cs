using System.Windows.Forms;

namespace TModCopy.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => AppErrors.Report(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            AppErrors.Report(e.ExceptionObject as Exception ?? new Exception("未识别的应用程序异常。"));
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
