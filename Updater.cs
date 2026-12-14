using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.RegularExpressions;
using Autodesk.Revit.UI;

namespace SleeveCheck
{
    public class UpdateInfo
    {
        public Version Latest;
        public string Tag, Notes, AssetUrl;
    }

    // Looks for a newer GitHub release and installs it after Revit is closed
    public static class Updater
    {
        public static string RevitVersion = "";
        public static UpdateInfo Pending;

        // "owner/repository", written into the DLL by the GitHub build. Empty in a local build.
        static string Repo
        {
            get
            {
                var m = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyMetadataAttribute), false)
                    .Cast<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "UpdateRepo");
                return m == null ? "" : (m.Value ?? "");
            }
        }

        public static bool Enabled { get { return Repo.Contains("/"); } }
        public static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }
        public static string CurrentText { get { return Current.ToString(3); } }

        static HttpClient NewClient(int seconds)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(seconds) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("BIMFinity-Updater");
            return http;
        }

        // Returns the newer release, or null (error is empty when simply up to date)
        public static UpdateInfo Check(out string error)
        {
            error = "";
            if (!Enabled) { error = "Updates are not set up in this build."; return null; }
            try
            {
                string json;
                using (var http = NewClient(8))
                    json = http.GetStringAsync("https://api.github.com/repos/" + Repo + "/releases/latest").Result;

                var tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                Version latest;
                if (!tag.Success || !Version.TryParse(tag.Groups[1].Value.TrimStart('v', 'V'), out latest)) return null;
                if (latest <= Current) return null;

                var asset = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*BIMFinity-" + RevitVersion + "\\.zip)\"");
                if (!asset.Success) return null;   // the files are still being built

                string notes = "";
                var body = Regex.Match(json, "\"body\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                if (body.Success)
                {
                    try { notes = Regex.Unescape(body.Groups[1].Value); } catch { notes = body.Groups[1].Value; }
                    if (notes.Length > 700) notes = notes.Substring(0, 700) + "...";
                }
                return new UpdateInfo { Latest = latest, Tag = tag.Groups[1].Value, Notes = notes, AssetUrl = asset.Groups[1].Value };
            }
            catch (Exception ex)
            {
                error = "Could not check for updates: " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message);
                return null;
            }
        }

        // Shows the update question; returns after the user chooses
        public static void Offer(UpdateInfo info)
        {
            var td = new TaskDialog("BIMFinity update")
            {
                MainInstruction = "BIMFinity " + info.Tag + " is available",
                MainContent = "You have version " + CurrentText + "." + (info.Notes.Length > 0 ? "\n\nWhat's new:\n" + info.Notes : ""),
                CommonButtons = TaskDialogCommonButtons.Close
            };
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Update now", "Downloads it now and installs it when you close Revit");
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Later");
            if (td.Show() != TaskDialogResult.CommandLink1) return;

            string error;
            if (Download(info, out error))
                TaskDialog.Show("BIMFinity update", "Downloaded. The update will be installed when you close Revit, and will be ready the next time you open it.");
            else
                TaskDialog.Show("BIMFinity update", "The update failed: " + error);
        }

        // Downloads the files and starts a hidden script that copies them once Revit has closed
        static bool Download(UpdateInfo info, out string error)
        {
            error = "";
            try
            {
                var temp = Path.Combine(Path.GetTempPath(), "BIMFinity_update");
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
                Directory.CreateDirectory(temp);

                var zip = Path.Combine(temp, "update.zip");
                using (var http = NewClient(120))
                    File.WriteAllBytes(zip, http.GetByteArrayAsync(info.AssetUrl).Result);
                var fresh = Path.Combine(temp, "new");
                ZipFile.ExtractToDirectory(zip, fresh);

                var newDll = Path.Combine(fresh, "SleeveCheck.dll");
                var newAddin = Path.Combine(fresh, "SleeveCheck.addin");
                if (!File.Exists(newDll) || !File.Exists(newAddin)) { error = "The downloaded file is incomplete."; return false; }

                var dll = Assembly.GetExecutingAssembly().Location;
                var addin = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(dll)), "SleeveCheck.addin");
                Func<string, string> q = s => "'" + s.Replace("'", "''") + "'";

                var script = Path.Combine(temp, "apply.ps1");
                File.WriteAllText(script,
                    "while (Get-Process Revit -ErrorAction SilentlyContinue) { Start-Sleep -Seconds 2 }\r\n" +
                    "try {\r\n" +
                    "  Copy-Item -LiteralPath " + q(newDll) + " -Destination " + q(dll) + " -Force -ErrorAction Stop\r\n" +
                    "  Copy-Item -LiteralPath " + q(newAddin) + " -Destination " + q(addin) + " -Force -ErrorAction Stop\r\n" +
                    "} catch { $_ | Out-File " + q(Path.Combine(temp, "apply_log.txt")) + " }\r\n");

                Process.Start(new ProcessStartInfo("powershell",
                    "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\"")
                { CreateNoWindow = true, UseShellExecute = false });
                return true;
            }
            catch (Exception ex)
            {
                error = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return false;
            }
        }
    }

    // The "Check for updates" button
    [Autodesk.Revit.Attributes.Transaction(Autodesk.Revit.Attributes.TransactionMode.Manual)]
    public class UpdateCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, Autodesk.Revit.DB.ElementSet set)
        {
            string error;
            var info = Updater.Check(out error);
            if (info != null) Updater.Offer(info);
            else TaskDialog.Show("BIMFinity update", error.Length > 0 ? error
                : "You have the latest version (" + Updater.CurrentText + ").");
            return Result.Succeeded;
        }
    }
}
