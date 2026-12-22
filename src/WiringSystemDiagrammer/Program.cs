using System;
using System.IO;
using System.Windows.Forms;

namespace WiringSystemDiagrammer
{
    internal static class Program
    {
        /// <param name="args">先頭に図面ファイル（.wsdx）のパスを渡すと起動時に開く。</param>
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Ui.Error(null, "処理中にエラーが発生しました。", e.Exception);
            Application.Run(new MainForm(0 < args.Length && File.Exists(args[0]) ? args[0] : null));
        }
    }
}
