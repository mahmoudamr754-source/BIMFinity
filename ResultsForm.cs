using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SleeveCheck
{
    public class ResultsForm : Form
    {
        readonly Action<string> onPick;
        readonly DataGridView grid = new DataGridView();
        readonly string[][] rows;

        public ResultsForm(string csv, int ok, string viewName, string path, Action<string> pick)
        {
            onPick = pick;
            rows = csv.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                      .Skip(1).Select(l => l.Split(',')).ToArray();
            Text = "BIMFinity - Sleeve Check v1.4  |  " + viewName;
            ClientSize = new Size(720, 520);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            BackColor = Color.White;

            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            foreach (var c in new[] { "Status", "Pipe ID", "Sleeve ID", "Offset mm" }) grid.Columns.Add(c, c);
            grid.CellClick += (s, e) => { if (e.RowIndex >= 0) Pick(); };

            // Coloured cards: click one to filter the table
            var cards = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 90, Padding = new Padding(8) };
            cards.Controls.Add(Card("All issues", rows.Length, Color.FromArgb(52, 73, 94), null));
            cards.Controls.Add(Card("No sleeve", Count("NO SLEEVE"), Color.FromArgb(192, 57, 43), "NO SLEEVE"));
            cards.Controls.Add(Card("Off center", Count("OFF CENTER"), Color.FromArgb(211, 132, 0), "OFF CENTER"));
            cards.Controls.Add(Card("Empty sleeve", Count("EMPTY SLEEVE"), Color.FromArgb(110, 110, 120), "EMPTY SLEEVE"));
            var good = Card("OK", ok, Color.FromArgb(39, 140, 80), null);
            good.Enabled = false;
            cards.Controls.Add(good);

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var close = new Button { Text = "Close", Width = 100, Height = 32 };
            close.Click += (s, e) => Close();
            var report = new Button { Text = "Open report", Width = 120, Height = 32 };
            var select = new Button { Text = "Select in model", Width = 140, Height = 32 };
            report.Click += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            };
            select.Click += (s, e) => Pick();
            bottom.Controls.AddRange(new Control[] { close, report, select });
            CancelButton = close;

            Controls.Add(grid);
            Controls.Add(cards);
            Controls.Add(bottom);
            Fill(null);
        }

        int Count(string status) { return rows.Count(r => r[0] == status); }

        Button Card(string title, int value, Color color, string filter)
        {
            var b = new Button { Text = value + "\n" + title, Width = 132, Height = 70, BackColor = color,
                                 ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            b.Click += (s, e) => Fill(filter);
            return b;
        }

        void Fill(string filter)
        {
            grid.Rows.Clear();
            foreach (var r in rows.Where(r => filter == null || r[0] == filter))
                grid.Rows.Add(r.Cast<object>().ToArray());
        }

        void Pick()
        {
            if (grid.CurrentRow == null) return;
            var id = (string)grid.CurrentRow.Cells[1].Value;
            if (id == "-") id = (string)grid.CurrentRow.Cells[2].Value;
            onPick(id);   // the window stays open
        }
    }
}
