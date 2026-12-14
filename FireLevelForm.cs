using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace SleeveCheck
{
    // Values the user can change; they are remembered for next time
    public class FireSettings
    {
        public double ExtraIn = 1;      // extra above and below, inches
        public double PlanM = 3;        // margin around the fire pipes in plan, metres
        public int Centre = 0;          // 0 smallest pipe, 1 largest pipe, 2 level + offset
        public double OffsetIn = 0;     // offset from the level, inches (Centre = 2)

        static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BIMFinity", "fire_level_check.txt"); }
        }

        public static FireSettings Load()
        {
            var s = new FireSettings();
            try
            {
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var p = line.Split('=');
                    if (p.Length != 2) continue;
                    double v;
                    if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                    if (p[0] == "extra") s.ExtraIn = v;
                    else if (p[0] == "plan") s.PlanM = v;
                    else if (p[0] == "centre") s.Centre = (int)v;
                    else if (p[0] == "offset") s.OffsetIn = v;
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new[]
                {
                    "extra=" + ExtraIn.ToString(CultureInfo.InvariantCulture),
                    "plan=" + PlanM.ToString(CultureInfo.InvariantCulture),
                    "centre=" + Centre,
                    "offset=" + OffsetIn.ToString(CultureInfo.InvariantCulture)
                });
            }
            catch { }
        }
    }

    public class FireLevelForm : Form
    {
        public int SelectedIndex = -1;
        public FireSettings Settings;
        readonly ListBox list = new ListBox { Location = new Point(12, 34), Size = new Size(356, 120), IntegralHeight = false };
        readonly TextBox extra = new TextBox { Location = new Point(290, 192), Width = 78, TextAlign = HorizontalAlignment.Right };
        readonly TextBox plan = new TextBox { Location = new Point(290, 222), Width = 78, TextAlign = HorizontalAlignment.Right };
        readonly ComboBox centre = new ComboBox { Location = new Point(208, 252), Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox offset = new TextBox { Location = new Point(290, 282), Width = 78, TextAlign = HorizontalAlignment.Right };

        public FireLevelForm(string[] levels, FireSettings s)
        {
            Settings = s;
            Text = "BIMFinity - Fire Level Check v1.4";
            ClientSize = new Size(380, 380);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            Font = new Font("Segoe UI", 10);

            list.Items.AddRange(levels);
            if (levels.Length > 0) list.SelectedIndex = 0;
            centre.Items.AddRange(new object[] { "Smallest pipe", "Largest pipe", "Level + offset" });
            centre.SelectedIndex = Math.Max(0, Math.Min(2, s.Centre));
            extra.Text = s.ExtraIn.ToString(CultureInfo.InvariantCulture);
            plan.Text = s.PlanM.ToString(CultureInfo.InvariantCulture);
            offset.Text = s.OffsetIn.ToString(CultureInfo.InvariantCulture);
            centre.SelectedIndexChanged += (a, b) => offset.Enabled = centre.SelectedIndex == 2;
            offset.Enabled = centre.SelectedIndex == 2;

            var run = new Button { Text = "Create 3D view", Location = new Point(228, 332), Size = new Size(140, 32) };
            var cancel = new Button { Text = "Cancel", Location = new Point(122, 332), Size = new Size(100, 32), DialogResult = DialogResult.Cancel };
            run.Click += (a, b) => Done();
            AcceptButton = run;
            CancelButton = cancel;

            Controls.Add(new Label { Text = "Level:", Location = new Point(12, 10), AutoSize = true });
            Controls.Add(list);
            Controls.Add(new Label { Text = "Section box", Location = new Point(12, 164), AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold) });
            Controls.Add(new Label { Text = "Extra above and below (in)", Location = new Point(12, 195), AutoSize = true });
            Controls.Add(new Label { Text = "Around fire pipes in plan (m)", Location = new Point(12, 225), AutoSize = true });
            Controls.Add(new Label { Text = "Centre on", Location = new Point(12, 255), AutoSize = true });
            Controls.Add(new Label { Text = "Offset from level (in)", Location = new Point(12, 285), AutoSize = true });
            Controls.AddRange(new Control[] { extra, plan, centre, offset, run, cancel });
        }

        // Accepts 1.5 and 1,5
        static bool Num(TextBox t, out double v)
        {
            var text = t.Text.Trim().Replace(',', '.');
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        void Done()
        {
            double e, p, o = 0;
            if (list.SelectedIndex < 0) return;
            if (!Num(extra, out e) || e < 0) { MessageBox.Show("Extra above and below must be a number (0 or more)."); return; }
            if (!Num(plan, out p) || p < 0) { MessageBox.Show("Plan margin must be a number (0 or more)."); return; }
            if (centre.SelectedIndex == 2 && !Num(offset, out o)) { MessageBox.Show("Offset must be a number."); return; }
            Settings.ExtraIn = e;
            Settings.PlanM = p;
            Settings.Centre = centre.SelectedIndex;
            if (centre.SelectedIndex == 2) Settings.OffsetIn = o;
            Settings.Save();
            SelectedIndex = list.SelectedIndex;
            DialogResult = DialogResult.OK;
        }
    }
}
