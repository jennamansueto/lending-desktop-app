using System;
using System.Windows.Forms;
using Contoso.LendingDesk.Forms;

namespace Contoso.LendingDesk
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
