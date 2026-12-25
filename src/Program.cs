using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace AccountVault
{
    internal static class Program
    {
        private const string MutexName = @"Local\AccountVault.Desktop.v1";
        private const string ShowEventName = @"Local\AccountVault.Desktop.Show.v1";

        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    SignalExistingInstance();
                    return;
                }
                try
                {
                    RunApplication();
                }
                catch (Exception ex)
                {
                    AppLog.Error("应用启动或运行失败", ex);
                    try
                    {
                        WinForms.MessageBox.Show(
                            "AccountVault 启动失败：\n" + ex.Message +
                            "\n\n详细日志已写入：\n" + AppPaths.LogFile,
                            "AccountVault", WinForms.MessageBoxButtons.OK,
                            WinForms.MessageBoxIcon.Error);
                    }
                    catch { }
                }
                finally
                {
                    try { mutex.ReleaseMutex(); }
                    catch { }
                }
            }
        }

        private static void RunApplication()
        {
            WinForms.Application.EnableVisualStyles();
            WinForms.Application.SetCompatibleTextRenderingDefault(false);

            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                AppLog.Error("未处理的异常", e.ExceptionObject as Exception);
            };
            TaskScheduler.UnobservedTaskException += delegate(object sender, UnobservedTaskExceptionEventArgs e)
            {
                AppLog.Error("后台任务异常", e.Exception);
                e.SetObserved();
            };

            using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs e)
                {
                    AppLog.Error("界面线程发生未处理异常", e.Exception);
                    e.Handled = true;
                    try
                    {
                        WinForms.MessageBox.Show(
                            "AccountVault 遇到一个错误：\n" + e.Exception.Message +
                            "\n\n详细日志已写入：\n" + AppPaths.LogFile,
                            "AccountVault", WinForms.MessageBoxButtons.OK,
                            WinForms.MessageBoxIcon.Warning);
                    }
                    catch { }
                };

                MainWindow window = new MainWindow();
                app.MainWindow = window;

                ThreadPool.RegisterWaitForSingleObject(showEvent,
                    delegate(object state, bool timedOut)
                    {
                        try { window.Dispatcher.BeginInvoke(new Action(window.ShowFromTray)); }
                        catch { }
                    }, null, Timeout.Infinite, false);

                AppLog.Info("应用启动 · " + Assembly.GetExecutingAssembly().GetName().Version);
                app.Run(window);
            }
        }

        private static void SignalExistingInstance()
        {
            try
            {
                using (EventWaitHandle showEvent = EventWaitHandle.OpenExisting(ShowEventName))
                {
                    showEvent.Set();
                }
            }
            catch
            {
                try
                {
                    WinForms.MessageBox.Show(
                        "AccountVault 已经在运行，请查看任务栏或系统托盘。",
                        "AccountVault", WinForms.MessageBoxButtons.OK,
                        WinForms.MessageBoxIcon.Information);
                }
                catch { }
            }
        }
    }
}
