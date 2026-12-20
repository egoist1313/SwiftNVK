using System.IO;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;

[assembly: ExtensionApplication(typeof(Nvk.Cad.Plugin))]
[assembly: CommandClass(typeof(Nvk.Cad.LispBridge))]

namespace Nvk.Cad
{
    public sealed class Plugin : IExtensionApplication
    {
        public void Initialize()
        {
            NvkSession.RootDir = FindRoot();
            try { NvkProfile.Load(); } catch { }
            try { NvkFactOpm.Attach(); }
            catch (System.Exception ex)
            {
                try { NvkLog.Write("[НВК] свойства палитры: " + ex.Message); } catch { }
            }
            var dm = Application.DocumentManager;
            dm.DocumentBecameCurrent += OnDoc;
            dm.DocumentCreated += OnDoc;
            var doc = dm.MdiActiveDocument;
            if (doc != null)
            {
                try
                {
                    NvkLayers.EnsureAll(doc.Database);
                    NvkPalette.SyncFromDoc(doc, true);
                    NvkEpLive.Attach(doc);
                    NvkSheets.Hook();
                }
                catch { }
                doc.Editor.WriteMessage(
                    "\n[НВК] Nvk.Cad " + NvkSession.Version
                    + "  НВК-ПАНЕЛЬ / NVKPANEL / НВК-ПОСТРОИТЬ");
            }
        }

        static string FindRoot()
        {
            try
            {
                string loc = typeof(Plugin).Assembly.Location;
                if (!string.IsNullOrEmpty(loc))
                {
                    string dir = Path.GetDirectoryName(loc);
                    // bin\v132 → bin → корень проекта
                    string parent = Path.GetDirectoryName(dir);
                    string root = Path.GetDirectoryName(parent);
                    if (!string.IsNullOrEmpty(root)
                        && (Directory.Exists(Path.Combine(root, "src"))
                            || File.Exists(Path.Combine(root, "nvk-log.txt"))))
                        return root;
                    if (!string.IsNullOrEmpty(parent)
                        && string.Equals(Path.GetFileName(dir), "bin", System.StringComparison.OrdinalIgnoreCase))
                        return parent;
                }
            }
            catch { }
            return @"E:\Новая папка\Lich15\Поперечник НВК";
        }

        public void Terminate()
        {
            try { NvkFactOpm.Detach(); } catch { }
            try
            {
                NvkEpLive.DetachAll();
                NvkSheets.Unhook();
                var dm = Application.DocumentManager;
                dm.DocumentBecameCurrent -= OnDoc;
                dm.DocumentCreated -= OnDoc;
            }
            catch { }
        }

        static void OnDoc(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                var doc = e.Document;
                NvkEpLive.Attach(doc);
                bool force = false;
                if (doc != null)
                {
                    string key = NvkUiState.MakeDocKey(doc.Database, doc.Name);
                    force = !NvkUiState.IsCurrent(key);
                }
                NvkPalette.SyncFromDoc(doc, force);
                NvkSheets.Hook();
            }
            catch { }
        }
    }
}
