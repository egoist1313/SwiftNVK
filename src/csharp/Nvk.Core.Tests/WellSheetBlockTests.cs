using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class WellSheetBlockTests
    {
        [Fact]
        public void FourStandardNames()
        {
            Assert.Equal("NVK-ЛИСТ-ПЕСОК", WellSheetBlock.StandardName(0));
            Assert.Equal("NVK-ЛИСТ-РАЗРАБОТКА", WellSheetBlock.StandardName(1));
            Assert.Equal("NVK-ЛИСТ-КОЛОДЕЦ", WellSheetBlock.StandardName(2));
            Assert.Equal("NVK-ЛИСТ-ЗАСЫПКА", WellSheetBlock.StandardName(3));
            Assert.Equal(0, WellSheetBlock.SheetIndex("ПЕСОК"));
            Assert.Equal(2, WellSheetBlock.SheetIndex("колодец"));
            Assert.Equal(-1, WellSheetBlock.SheetIndex(""));
        }

        [Fact]
        public void CopyAddsSuffixAndStandardStaysBare()
        {
            Assert.Equal("NVK-ЛИСТ-ПЕСОК", WellSheetBlock.VersionName(0, ""));
            Assert.Equal("NVK-ЛИСТ-ПЕСОК", WellSheetBlock.VersionName(0, "  "));
            Assert.Equal("NVK-ЛИСТ-КОЛОДЕЦ-2", WellSheetBlock.VersionName(2, "2"));
        }

        [Fact]
        public void SplitReadsStemAndSuffix()
        {
            string stem, suf;
            Assert.True(WellSheetBlock.Split("NVK-ЛИСТ-ПЕСОК", out stem, out suf));
            Assert.Equal("ПЕСОК", stem);
            Assert.Equal("", suf);
            Assert.True(WellSheetBlock.Split("NVK-ЛИСТ-ЗАСЫПКА-3", out stem, out suf));
            Assert.Equal("ЗАСЫПКА", stem);
            Assert.Equal("3", suf);
            Assert.False(WellSheetBlock.Split("NVK-ALBUM", out stem, out suf));
        }

        [Fact]
        public void NextCopyIsOnePastTheHighestNumber()
        {
            var names = new[]
            {
                "NVK-ЛИСТ-ПЕСОК",
                "NVK-ЛИСТ-ПЕСОК-2",
                "NVK-ЛИСТ-РАЗРАБОТКА-2",
                "Другой"
            };
            var suf = WellSheetBlock.Suffixes(names);
            Assert.Equal("", suf[0]);
            Assert.Contains("2", suf);
            Assert.Equal("3", WellSheetBlock.NextSuffix(suf));
            Assert.Equal("стандарт", WellSheetBlock.LabelOf(""));
            Assert.Equal("", WellSheetBlock.SuffixFromLabel("стандарт"));
            Assert.Equal("3", WellSheetBlock.SuffixFromLabel("3"));
        }

        [Fact]
        public void CopyNameKeepsWordsAndDropsBlockMarks()
        {
            Assert.Equal("К2 песок", WellSheetBlock.CleanSuffix("  К2   песок  "));
            Assert.Equal("К2", WellSheetBlock.CleanSuffix("К2<>/:*?"));
            Assert.Equal("", WellSheetBlock.CleanSuffix("   "));
            Assert.Equal("NVK-ЛИСТ-ПЕСОК-К2 песок", WellSheetBlock.VersionName(0, "К2 песок"));
        }
    }
}
