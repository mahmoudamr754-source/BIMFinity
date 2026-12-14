using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace SleeveCheck
{
    [Transaction(TransactionMode.Manual)]
    public class Command : IExternalCommand
    {
        const double MM = 304.8, Tolerance = 10.0, Search = 300.0 / MM;

        static ResultsForm window;

        // Revit only allows model actions from a modeless window through an external event
        class Zoom : IExternalEventHandler
        {
            public Document Doc;
            public ElementId Target;
            public string GetName() { return "BIMFinity zoom"; }
            public void Execute(UIApplication app)
            {
                var uidoc = app.ActiveUIDocument;
                if (uidoc == null || !Doc.IsValidObject || !uidoc.Document.Equals(Doc)) return;
                if (Doc.GetElement(Target) == null) return;
                var ids = new List<ElementId> { Target };
                uidoc.Selection.SetElementIds(ids);
                uidoc.ShowElements(ids);
            }
        }

        class RevitWindow : System.Windows.Forms.IWin32Window { public IntPtr Handle { get; set; } }

        class Run { public Pipe P; public Curve C; public double X, Y, Z0, Z1; }
        class Box { public Element E; public double X, Y, Z0, Z1; }

        static double Dist(Run p, Box s) { return Math.Sqrt(Math.Pow(p.X - s.X, 2) + Math.Pow(p.Y - s.Y, 2)); }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet set)
        {
            var uidoc = data.Application.ActiveUIDocument;
            var doc = uidoc.Document;
            try
            {
                // Only results inside the active view are reported
                // Let the user choose the view: the active one, or any plan or 3D view
                var views = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                    .Where(v => !v.IsTemplate && (v is View3D || (v is ViewPlan && ((ViewPlan)v).GenLevel != null)))
                    .OrderBy(v => v.Name).ToList();
                var names = new[] { "Active view  (" + doc.ActiveView.Name + ")" }
                    .Concat(views.Select(v => v.Name + "   [" + v.ViewType + "]")).ToArray();
                View view;
                using (var picker = new ViewPickerForm(names))
                {
                    picker.ShowDialog();
                    if (picker.SelectedIndex < 0) return Result.Cancelled;
                    view = picker.SelectedIndex == 0 ? doc.ActiveView : views[picker.SelectedIndex - 1];
                }
                if (view.Id != doc.ActiveView.Id) uidoc.ActiveView = view;
                var plan = view as ViewPlan;
                var view3d = view as View3D;
                if (view3d == null && (plan == null || plan.GenLevel == null))
                {
                    TaskDialog.Show("Sleeve Check", "Open a plan view or a 3D view first.");
                    return Result.Cancelled;
                }
                var visible = new HashSet<ElementId>(new FilteredElementCollector(doc, view.Id).ToElementIds());
                Func<double, double, double, bool> inView = (x, y, z) =>
                {
                    // Plan: the slab of this level (600 mm above or below it)
                    if (plan != null) return Math.Abs(z - plan.GenLevel.ProjectElevation) <= 600.0 / MM;
                    if (!view3d.IsSectionBoxActive) return true;
                    var box = view3d.GetSectionBox();
                    var q = box.Transform.Inverse.OfPoint(new XYZ(x, y, z));
                    return q.X >= box.Min.X && q.X <= box.Max.X && q.Y >= box.Min.Y && q.Y <= box.Max.Y
                        && q.Z >= box.Min.Z && q.Z <= box.Max.Z;
                };

                // The family of the picked element is treated as the sleeve family
                var picked = doc.GetElement(uidoc.Selection.PickObject(ObjectType.Element, "Pick one sleeve")) as FamilyInstance;
                if (picked == null) { TaskDialog.Show("Sleeve Check", "That is not a family. Pick a sleeve."); return Result.Cancelled; }
                var family = picked.Symbol.Family.Id;

                var pipes = new List<Run>();
                foreach (Pipe p in new FilteredElementCollector(doc).OfClass(typeof(Pipe)))
                {
                    var c = ((LocationCurve)p.Location).Curve;
                    XYZ a = c.GetEndPoint(0), b = c.GetEndPoint(1);
                    if (Math.Abs((b - a).Normalize().Z) > 0.99)
                        pipes.Add(new Run { P = p, C = c, X = a.X, Y = a.Y, Z0 = Math.Min(a.Z, b.Z), Z1 = Math.Max(a.Z, b.Z) });
                }

                var sleeves = new List<Box>();
                foreach (FamilyInstance s in new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)))
                {
                    var bb = s.get_BoundingBox(null);
                    if (bb != null && s.Symbol.Family.Id.Equals(family))
                        sleeves.Add(new Box { E = s, X = (bb.Min.X + bb.Max.X) / 2, Y = (bb.Min.Y + bb.Max.Y) / 2, Z0 = bb.Min.Z, Z1 = bb.Max.Z });
                }

                var csv = new StringBuilder("Status,Pipe ID,Sleeve ID,Offset mm\r\n");
                int ok = 0, issues = 0, floors = 0;
                foreach (var s in sleeves)
                {
                    if (!visible.Contains(s.E.Id) || !inView(s.X, s.Y, (s.Z0 + s.Z1) / 2)) continue;
                    var p = pipes.Where(r => r.Z0 < s.Z1 && r.Z1 > s.Z0 && Dist(r, s) <= Search)
                                 .OrderBy(r => Dist(r, s)).FirstOrDefault();
                    if (p == null) { csv.AppendLine("EMPTY SLEEVE,-," + s.E.Id + ",-"); issues++; continue; }
                    double off = Math.Round(Dist(p, s) * MM, 1);
                    if (off <= Tolerance) ok++;
                    else { csv.AppendLine("OFF CENTER," + p.P.Id + "," + s.E.Id + "," + off.ToString(System.Globalization.CultureInfo.InvariantCulture)); issues++; }
                }

                var sources = new List<Tuple<Document, Transform>> { Tuple.Create(doc, Transform.Identity) };
                foreach (RevitLinkInstance link in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)))
                    if (link.GetLinkDocument() != null)
                        sources.Add(Tuple.Create(link.GetLinkDocument(), link.GetTotalTransform()));

                foreach (var src in sources)
                    foreach (Floor floor in new FilteredElementCollector(src.Item1).OfClass(typeof(Floor)))
                    {
                        floors++;
                        var geo = floor.get_Geometry(new Options());
                        if (geo == null) continue;
                        foreach (var solid in geo.OfType<Solid>().Where(x => x.Volume > 0))
                            foreach (var p in pipes)
                            {
                                var hit = solid.IntersectWithCurve(p.C.CreateTransformed(src.Item2.Inverse), new SolidCurveIntersectionOptions());
                                for (int i = 0; i < hit.SegmentCount; i++)
                                {
                                    double z = src.Item2.OfPoint(hit.GetCurveSegment(i).Evaluate(0.5, true)).Z;
                                    if (visible.Contains(p.P.Id) && inView(p.X, p.Y, z) && !sleeves.Any(s => Dist(p, s) <= Search && z >= s.Z0 && z <= s.Z1))
                                    { csv.AppendLine("NO SLEEVE," + p.P.Id + ",-,-"); issues++; }
                                }
                            }
                    }

                var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "SleeveCheck_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
                File.WriteAllText(path, csv.ToString(), Encoding.UTF8);
                // Modeless window: it stays open while you work in the model
                var zoom = new Zoom { Doc = doc };
                var zoomEvent = ExternalEvent.Create(zoom);
                var lookup = new Dictionary<string, ElementId>();
                foreach (var r in pipes) lookup[r.P.Id.ToString()] = r.P.Id;
                foreach (var r in sleeves) lookup[r.E.Id.ToString()] = r.E.Id;

                if (window != null && !window.IsDisposed) window.Close();
                window = new ResultsForm(csv.ToString(), ok, view.Name, path, id =>
                {
                    if (lookup.TryGetValue(id, out zoom.Target)) zoomEvent.Raise();
                });
                window.Show(new RevitWindow { Handle = data.Application.MainWindowHandle });
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex) { message = ex.Message; return Result.Failed; }
        }
    }
}
