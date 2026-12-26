using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class PipeSheetBlockTests
    {
        [Fact]
        public void FiveStandardNamesStayOffWellPrefix()
        {
            Assert.Equal(5, PipeSheetBlock.Count);
            Assert.Equal("NVK-ТЛИСТ-РАЗРАБОТКА", PipeSheetBlock.StandardName(0));
            Assert.Equal("NVK-ТЛИСТ-ПЕСОК", PipeSheetBlock.StandardName(1));
            Assert.Equal("NVK-ТЛИСТ-ТРУБА", PipeSheetBlock.StandardName(2));
            Assert.Equal("NVK-ТЛИСТ-ЗАЩИТА", PipeSheetBlock.StandardName(3));
            Assert.Equal("NVK-ТЛИСТ-ЗАСЫПКА", PipeSheetBlock.StandardName(4));
            Assert.Equal(0, PipeSheetBlock.KindIndex(ProfileKind.Razrabotka));
            Assert.Equal(4, PipeSheetBlock.KindIndex(ProfileKind.Zasypka));
            Assert.False(WellSheetBlock.Split(PipeSheetBlock.StandardName(1), out _, out _));
        }

        [Fact]
        public void VersionSuffixSplits()
        {
            string stem, suf;
            Assert.True(PipeSheetBlock.Split("NVK-ТЛИСТ-ТРУБА-2", out stem, out suf));
            Assert.Equal("ТРУБА", stem);
            Assert.Equal("2", suf);
            Assert.Equal("NVK-ТЛИСТ-ЗАСЫПКА", PipeSheetBlock.VersionName(4, "  "));
            Assert.Equal("NVK-ТЛИСТ-ПЕСОК-К2", PipeSheetBlock.VersionName(1, "К2"));
            Assert.Equal("", PipeSheetBlock.SuffixFromLabel("стандарт"));
        }
    }
}
