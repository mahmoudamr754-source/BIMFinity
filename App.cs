using System.Linq;
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Autodesk.Revit.UI;

namespace SleeveCheck
{
    // Adds the BIMFinity tab and the Sleeve Check button when Revit starts
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication app)
        {
            const string tab = "BIMFinity";
            try { app.CreateRibbonTab(tab); } catch (Autodesk.Revit.Exceptions.ArgumentException) { }

            var panel = app.GetRibbonPanels(tab).FirstOrDefault(p => p.Name == "Coordination")
                        ?? app.CreateRibbonPanel(tab, "Coordination");

            var button = (PushButton)panel.AddItem(new PushButtonData("SleeveCheck", "Sleeve\nCheck",
                typeof(App).Assembly.Location, typeof(Command).FullName));
            var fire = (PushButton)panel.AddItem(new PushButtonData("FireLevelCheck", "Fire Level\nCheck",
                typeof(App).Assembly.Location, typeof(FireLevelCommand).FullName));
            fire.LargeImage = FireIcon(32);
            fire.Image = FireIcon(16);
            fire.ToolTip = "3D view of a level, cut around the fire pipes (v1.4)";
            button.LargeImage = Icon(32);
            button.Image = Icon(16);
            button.ToolTip = "Check sleeves and pipes at slab openings (v1.4)";

            var upPanel = app.GetRibbonPanels(tab).FirstOrDefault(p => p.Name == "Updates")
                          ?? app.CreateRibbonPanel(tab, "Updates");
            var up = (PushButton)upPanel.AddItem(new PushButtonData("CheckUpdates", "Check for\nUpdates",
                typeof(App).Assembly.Location, typeof(UpdateCommand).FullName));
            up.LargeImage = UpdateIcon(32);
            up.Image = UpdateIcon(16);
            up.ToolTip = "BIMFinity v" + Updater.CurrentText + " - check for a newer version";

            // Look for an update in the background, then ask the user when Revit is idle
            Updater.RevitVersion = app.ControlledApplication.VersionNumber;
            if (Updater.Enabled)
            {
                var check = Task.Run(() => { string e; Updater.Pending = Updater.Check(out e); });
                EventHandler<Autodesk.Revit.UI.Events.IdlingEventArgs> idle = null;
                idle = (sender, args) =>
                {
                    if (!check.IsCompleted) return;
                    app.Idling -= idle;
                    if (Updater.Pending != null) Updater.Offer(Updater.Pending);
                };
                app.Idling += idle;
            }
            return Result.Succeeded;
        }

        // Icon drawn in code: a down arrow
        static ImageSource UpdateIcon(double size)
        {
            double k = size / 32.0;
            var g = new DrawingGroup();
            using (var dc = g.Open())
            {
                dc.PushTransform(new ScaleTransform(k, k));
                dc.DrawGeometry(Brushes.SteelBlue, new Pen(Brushes.DarkSlateBlue, 1.5), Geometry.Parse("M12,3 H20 V14 H26 L16,27 L6,14 H12 Z"));
                dc.DrawRectangle(Brushes.DimGray, null, new Rect(5, 28, 22, 2.5));
                dc.Pop();
            }
            return new DrawingImage(g);
        }

        // Icon drawn in code: a slab with a round opening, a sleeve and a pipe
        static ImageSource Icon(double size)
        {
            double k = size / 32.0;
            var g = new DrawingGroup();
            using (var dc = g.Open())
            {
                dc.PushTransform(new ScaleTransform(k, k));
                dc.DrawRectangle(Brushes.Silver, new Pen(Brushes.DimGray, 2), new Rect(2, 2, 28, 28));
                dc.DrawEllipse(Brushes.White, new Pen(Brushes.OrangeRed, 3), new Point(16, 16), 10, 10);
                dc.DrawEllipse(Brushes.DodgerBlue, null, new Point(16, 16), 5, 5);
                dc.Pop();
            }
            return new DrawingImage(g);
        }

        // Icon drawn in code: a thin slice (section box) with a red fire pipe
        static ImageSource FireIcon(double size)
        {
            double k = size / 32.0;
            var g = new DrawingGroup();
            using (var dc = g.Open())
            {
                dc.PushTransform(new ScaleTransform(k, k));
                dc.DrawRectangle(Brushes.White, new Pen(Brushes.DimGray, 2), new Rect(2, 9, 28, 14));
                dc.DrawRectangle(Brushes.Silver, null, new Rect(3, 22, 26, 2));
                dc.DrawEllipse(Brushes.OrangeRed, new Pen(Brushes.DarkRed, 1.5), new Point(16, 16), 5, 5);
                dc.Pop();
            }
            return new DrawingImage(g);
        }

        public Result OnShutdown(UIControlledApplication app) { return Result.Succeeded; }
    }
}
