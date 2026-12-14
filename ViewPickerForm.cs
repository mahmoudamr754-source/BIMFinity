using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SleeveCheck
{
    public class ViewPickerForm : Form
    {
        public int SelectedIndex = -1;
        readonly TextBox search = new TextBox { Dock = DockStyle.Top };
        readonly ListBox list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
        readonly string[] names;

        class Item
        {
            public int Index; public string Name;
            public override string ToString() { return Name; }
        }

        public ViewPickerForm(string[] viewNames, string title = "BIMFinity - Select view", string runText = "Run check")
        {
            names = viewNames;
            Text = title;
            ClientSize = new Size(420, 420);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            Padding = new Padding(10);

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 45, FlowDirection = FlowDirection.RightToLeft };
            var cancel = new Button { Text = "Cancel", Width = 100, Height = 32, DialogResult = DialogResult.Cancel };
            var run = new Button { Text = runText, Width = 120, Height = 32 };
            bottom.Controls.AddRange(new Control[] { cancel, run });
            run.Click += (s, e) => Done();
            list.DoubleClick += (s, e) => Done();
            search.TextChanged += (s, e) => Fill();
            AcceptButton = run;
            CancelButton = cancel;

            Controls.Add(list);
            Controls.Add(search);
            Controls.Add(bottom);
            Fill();
        }

        // Lists the views whose name contains the search text
        void Fill()
        {
            list.Items.Clear();
            list.Items.AddRange(names.Select((n, i) => new Item { Index = i, Name = n })
                .Where(x => x.Name.IndexOf(search.Text, StringComparison.OrdinalIgnoreCase) >= 0)
                .Cast<object>().ToArray());
            if (list.Items.Count > 0) list.SelectedIndex = 0;
        }

        void Done()
        {
            var item = list.SelectedItem as Item;
            if (item == null) return;
            SelectedIndex = item.Index;
            DialogResult = DialogResult.OK;
        }
    }
}
