using System;
using System.IO;
using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class WellNotesTests
    {
        [Fact]
        public void VariantsStayOnDiskAndTheNextReadSeesTheEdit()
        {
            string dir = Path.Combine(Path.GetTempPath(), "nvk-notes-" + Guid.NewGuid().ToString("N"));
            try
            {
                WellNotes.Ensure(dir);
                Assert.Equal(WellNotes.DefaultName, WellNotes.ActiveName(dir));
                Assert.Contains(WellNotes.ShortName, WellNotes.Names(dir));
                Assert.Contains("МСК-74", WellNotes.Body(dir));
                WellNotes.SetActive(dir, WellNotes.ShortName);
                Assert.Equal(WellNotes.ShortName, WellNotes.ActiveName(dir));
                Assert.DoesNotContain("тахеометр", WellNotes.Body(dir));
                string path = WellNotes.PathOf(dir, WellNotes.ShortName);
                File.WriteAllText(path, "Примечание:\nСвоя строка.\n");
                Assert.Contains("Своя строка", WellNotes.Body(dir));
                string copy = WellNotes.AddCopy(dir);
                Assert.StartsWith("Примечание ", copy);
                Assert.Equal(copy, WellNotes.ActiveName(dir));
                Assert.Contains("Своя строка", WellNotes.BodyOf(dir, copy));
                Assert.Equal("а\\Pб\\{в\\}", WellNotes.ToMText("а\r\nб{в}"));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
