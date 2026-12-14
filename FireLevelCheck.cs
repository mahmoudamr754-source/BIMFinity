using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

namespace SleeveCheck
{
    // Creates a 3D view of one level, cut around the fire pipes of that level
    [Transaction(TransactionMode.Manual)]
    public class FireLevelCommand : IExternalCommand
    {
        const double Inch = 1.0 / 12.0;   // Revit units are feet

        static bool IsFire(Pipe p)
        {
            var sys = p.MEPSystem as PipingSystem;
            if (sys != null)
            {
                var t = sys.SystemType;
                if (t == PipeSystemType.FireProtectWet || t == PipeSystemType.FireProtectDry ||
                    t == PipeSystemType.FireProtectPreaction || t == PipeSystemType.FireProtectOther) return true;
            }
            var cls = p.get_Parameter(BuiltInParameter.RBS_SYSTEM_CLASSIFICATION_PARAM);
            return cls != null && (cls.AsString() ?? "").IndexOf("fire", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet set)
        {
            var uidoc = data.Application.ActiveUIDocument;
            var doc = uidoc.Document;
            try
            {
                var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                    .OrderBy(l => l.ProjectElevation).ToList();
                if (levels.Count == 0) { TaskDialog.Show("Fire Level Check", "No levels in this project."); return Result.Cancelled; }

                int index;
                FireSettings settings;
                using (var picker = new FireLevelForm(levels.Select(l => l.Name).ToArray(), FireSettings.Load()))
                {
                    picker.ShowDialog();
                    index = picker.SelectedIndex;
                    settings = picker.Settings;
                }
                if (index < 0) return Result.Cancelled;
                double marginXY = settings.PlanM / 0.3048;   // metres to feet

                var level = levels[index];
                double z0 = level.ProjectElevation;
                double z1 = index + 1 < levels.Count ? levels[index + 1].ProjectElevation : double.MaxValue;

                // Horizontal fire pipes whose middle lies between this level and the next one
                var pipes = new List<Pipe>();
                foreach (Pipe p in new FilteredElementCollector(doc).OfClass(typeof(Pipe)))
                {
                    if (!IsFire(p)) continue;
                    var c = ((LocationCurve)p.Location).Curve;
                    XYZ a = c.GetEndPoint(0), b = c.GetEndPoint(1);
                    if (Math.Abs((b - a).Normalize().Z) > 0.7) continue;
                    double z = (a.Z + b.Z) / 2;
                    if (z >= z0 && z < z1) pipes.Add(p);
                }
                if (pipes.Count == 0)
                {
                    TaskDialog.Show("Fire Level Check", "No horizontal fire pipes found on " + level.Name + ".");
                    return Result.Cancelled;
                }

                Func<Pipe, double> dia = p => p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).AsDouble();
                Func<Pipe, double> midZ = p =>
                {
                    var c = ((LocationCurve)p.Location).Curve;
                    return (c.GetEndPoint(0).Z + c.GetEndPoint(1).Z) / 2;
                };
                var smallest = pipes.OrderBy(dia).ThenBy(midZ).First();
                double maxDia = pipes.Max(dia);
                var largest = pipes.OrderByDescending(dia).ThenBy(midZ).First();
                double zRef = settings.Centre == 1 ? midZ(largest)
                            : settings.Centre == 2 ? level.ProjectElevation + settings.OffsetIn * Inch
                            : midZ(smallest);
                double half = maxDia / 2 + settings.ExtraIn * Inch;   // largest pipe radius + extra

                // Plan extent: fire pipes of this level, plus a margin
                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                foreach (var p in pipes)
                {
                    var bb = p.get_BoundingBox(null);
                    if (bb == null) continue;
                    minX = Math.Min(minX, bb.Min.X); minY = Math.Min(minY, bb.Min.Y);
                    maxX = Math.Max(maxX, bb.Max.X); maxY = Math.Max(maxY, bb.Max.Y);
                }

                string name = "Fire Level Check - " + level.Name;
                View3D view = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>()
                    .FirstOrDefault(v => !v.IsTemplate && v.Name == name);

                using (var t = new Transaction(doc, "Fire Level Check 3D view"))
                {
                    t.Start();
                    if (view == null)
                    {
                        var type = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                            .First(v => v.ViewFamily == ViewFamily.ThreeDimensional);
                        view = View3D.CreateIsometric(doc, type.Id);
                        view.Name = name;
                    }
                    var box = new BoundingBoxXYZ
                    {
                        Min = new XYZ(minX - marginXY, minY - marginXY, zRef - half),
                        Max = new XYZ(maxX + marginXY, maxY + marginXY, zRef + half)
                    };
                    view.SetSectionBox(box);
                    view.IsSectionBoxActive = true;
                    t.Commit();
                }
                uidoc.ActiveView = view;

                TaskDialog.Show("Fire Level Check", string.Format(
                    "View: {0}\nFire pipes: {1}\nSmallest: {2:0.##} in\nLargest: {3:0.##} in\nSection box: {4:0.##} in above and below ({5})",
                    name, pipes.Count, dia(smallest) * 12, maxDia * 12, half * 12,
                    settings.Centre == 1 ? "largest pipe centre" : settings.Centre == 2 ? "level + offset" : "smallest pipe centre"));
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex) { message = ex.Message; return Result.Failed; }
        }
    }
}
