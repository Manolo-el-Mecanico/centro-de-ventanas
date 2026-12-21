using System;
using System.Threading;
using System.Windows.Forms;

namespace CentroDeVentanas
{
    internal class TrayContext : ApplicationContext
    {
        public TrayContext(MainForm form, bool startHidden)
        {
            form.FormClosed += delegate { ExitThread(); };
            if (!startHidden) form.Show();
            form.OfferMiniRecovery();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\CentroDeVentanas_InstanciaUnica", out createdNew))
            {
                if (!createdNew)
                {
                    IntPtr existing = Native.FindWindow(null, "Centro de Ventanas");
                    if (existing != IntPtr.Zero)
                    {
                        Native.PostMessage(existing, Native.WM_SHOW_PANEL, IntPtr.Zero, IntPtr.Zero);
                    }
                    else
                    {
                        MessageBox.Show("Centro de Ventanas ya está abierto. Busca su icono en la bandeja del sistema.",
                            "Centro de Ventanas", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show("Ha ocurrido un error inesperado:\r\n" + e.Exception.Message,
                        "Centro de Ventanas", MessageBoxButtons.OK, MessageBoxIcon.Error);
                };

                AppSettings settings = AppSettings.Load();
                bool startHidden = settings.StartMinimized || HasArg(args, "--tray");

                using (MainForm form = new MainForm(settings))
                {
                    Application.Run(new TrayContext(form, startHidden));
                }
            }
        }

        private static bool HasArg(string[] args, string arg)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], arg, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
