using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class PipeDiamTests
    {
        [Theory]
        [InlineData("Труба полиэтиленовая 160 мм ПЭ100 SDR17", 0.160)]
        [InlineData("DN160 PE100", 0.160)]
        [InlineData("dn 160", 0.160)]
        [InlineData("Ду160", 0.160)]
        [InlineData("Дн 200", 0.200)]
        [InlineData("Ø160", 0.160)]
        [InlineData("∅50", 0.050)]
        [InlineData("160мм", 0.160)]
        [InlineData("160 mm", 0.160)]
        [InlineData("160,5 мм", 0.1605)]
        [InlineData("3 мм 160 мм", 0.160)]
        [InlineData("20 мм", 0.020)]
        [InlineData("4000 мм", 4.0)]
        public void ReadsADiameterFromTheText(string text, double meters)
        {
            Assert.Equal(meters, PipeDiam.FromText(text), 5);
        }

        [Theory]
        [InlineData("")]
        [InlineData("SDR17")]
        [InlineData("ПЭ100")]
        [InlineData("ПЭ100 SDR17")]
        [InlineData("15 мм")]
        [InlineData("5000 мм")]
        public void MaterialCodesAreNotADiameter(string text)
        {
            Assert.Equal(0.0, PipeDiam.FromText(text), 5);
        }

        [Fact]
        public void EmptyAndNullStayZero()
        {
            Assert.Equal(0.0, PipeDiam.FromText(null, "", null), 5);
        }

        [Fact]
        public void LaterTextSuppliesTheSize()
        {
            Assert.Equal(0.160, PipeDiam.FromText("SDR17", "Труба полиэтиленовая 160 мм ПЭ100 SDR17"), 5);
        }

        [Fact]
        public void Ug5OutgoingKeepsTheTypedInvert()
        {
            PipeDiam.Resolve(0.0, out double diam, out double radius,
                "", "Труба полиэтиленовая 160 мм ПЭ100 SDR17", null);
            Assert.Equal(0.160, diam, 5);
            Assert.Equal(0.0, radius, 5);
            const double z = 198.815;
            Assert.Equal(198.815, z - radius, 3);
            Assert.Equal(198.975, z + diam, 3);
        }

        [Fact]
        public void CivilSizeStillDropsToTheInvert()
        {
            PipeDiam.Resolve(0.16, out double diam, out double radius, "300 мм");
            Assert.Equal(0.16, diam, 5);
            Assert.Equal(0.08, radius, 5);
        }

        [Fact]
        public void BlankSizeDoesNotInvent300()
        {
            PipeDiam.Resolve(0.0, out double diam, out double radius, "", "SDR17", "ПЭ100");
            Assert.Equal(0.0, diam, 5);
            Assert.Equal(0.0, radius, 5);
        }
    }
}
