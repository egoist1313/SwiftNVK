using System.Diagnostics;
using System.IO;
using Nvk.Core;

namespace Nvk.Cad
{
    /// <summary>Папка примечаний рядом с settings.txt. Одни варианты на все чертежи.</summary>
    static class WellNoteStore
    {
        public static string Dir =>
            Path.Combine(Path.GetDirectoryName(NvkProfile.Path) ?? "", "notes");

        public static string ActiveBody()
        {
            WellNotes.Ensure(Dir);
            return WellNotes.Body(Dir);
        }

        public static void OpenActive()
        {
            WellNotes.Ensure(Dir);
            string path = WellNotes.PathOf(Dir, WellNotes.ActiveName(Dir));
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
    }
}
