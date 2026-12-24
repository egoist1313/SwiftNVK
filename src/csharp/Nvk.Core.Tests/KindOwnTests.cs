using System.Collections.Generic;
using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class KindOwnTests
    {
        static List<KindBox> TwoSheets()
        {
            var l3 = new KindBox { Level = 3 };
            l3.Include(0, 100, 200, 180);
            var l4 = new KindBox { Level = 4 };
            l4.Include(0, -200, 200, -120);
            return new List<KindBox> { l3, l4 };
        }

        [Fact]
        public void TableUnderProfileBelongsToThatSheet()
        {
            Assert.Equal(3, KindOwn.Of(40, 50, TwoSheets()));
        }

        [Fact]
        public void BodyOfLowerSheetStaysThere()
        {
            Assert.Equal(4, KindOwn.Of(40, -150, TwoSheets()));
        }

        [Fact]
        public void GapBetweenSheetsBelongsToNobody()
        {
            Assert.Equal(0, KindOwn.Of(40, -40, TwoSheets()));
        }
    }
}
