using System;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace WiringSystemDiagrammer
{
    /// <summary>画面共通の部品。</summary>
    internal static class Ui
    {
        public const string AppName = "WiringSystemDiagrammer";
        public const string FontName = "Meiryo UI";
        public static readonly Font Font = new Font(FontName, 9f);

        public static void Error(IWin32Window owner, string message, Exception ex)
        {
            MessageBox.Show(owner, message + "\n\n" + ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        public static void Info(IWin32Window owner, string message)
        {
            MessageBox.Show(owner, message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static bool Confirm(IWin32Window owner, string message)
        {
            return MessageBox.Show(owner, message, AppName, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }

        public static Button Button(string text, Action click)
        {
            var button = new Button
            {
                Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(4, 1, 4, 1)
            };
            button.Click += (s, e) => click();
            return button;
        }

        public static Label Label(string text)
        {
            return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 3) };
        }

        public static DataGridView Grid(bool readOnly)
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, RowHeadersVisible = false, ReadOnly = readOnly,
                BackgroundColor = Color.White, BorderStyle = BorderStyle.None,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(235, 239, 244);
            grid.EnableHeadersVisualStyles = false;
            return grid;
        }

        public static DataGridViewTextBoxColumn Column(string name, string header, int width, bool readOnly = false)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name, HeaderText = header, Width = width, ReadOnly = readOnly,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
        }

        /// <summary>Excel で文字化けしないよう BOM 付き UTF-8 で保存する。</summary>
        public static void SaveCsv(IWin32Window owner, string defaultName, string csv)
        {
            using (var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = defaultName })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                try
                {
                    System.IO.File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(true));
                }
                catch (Exception ex)
                {
                    Error(owner, "CSV を保存できませんでした。", ex);
                }
            }
        }
    }
}
