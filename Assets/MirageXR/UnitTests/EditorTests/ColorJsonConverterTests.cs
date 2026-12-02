using LearningExperienceEngine.DataModel;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests
{
    public class ColorJsonConverterTests
    {
        [TestCase("#fbbf24", 251, 191, 36, 255)]
        [TestCase("#000000", 0, 0, 0, 255)]
        [TestCase("#FF000080", 255, 0, 0, 128)]
        [TestCase("#0f0", 0, 255, 0, 255)]
        public void Deserialize_HexColor_ParsesColor(string hex, int r, int g, int b, int a)
        {
            var data = Deserialize($"\"{hex}\"");

            AssertColor(new Color32((byte)r, (byte)g, (byte)b, (byte)a), data.FontColor);
        }

        [Test]
        public void Deserialize_RgbaColor_ParsesColor()
        {
            var data = Deserialize("\"RGBA(1.000, 0.500, 0.000, 0.250)\"");

            AssertColor(new Color(1f, 0.5f, 0f, 0.25f), data.FontColor);
        }

        [Test]
        public void SerializeThenDeserialize_RoundTripsColor()
        {
            var original = new LabelContentData { FontColor = new Color(0.2f, 0.4f, 0.6f, 1f) };

            var result = JsonConvert.DeserializeObject<LabelContentData>(JsonConvert.SerializeObject(original));

            AssertColor(original.FontColor, result.FontColor);
        }

        [Test]
        public void Deserialize_InvalidHexColor_ReturnsMagentaAndLogsError()
        {
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("ArgumentException: value #zzzzzz"));

            var data = Deserialize("\"#zzzzzz\"");

            Assert.AreEqual(Color.magenta, data.FontColor);
        }

        private static LabelContentData Deserialize(string fontColorJson)
        {
            return JsonConvert.DeserializeObject<LabelContentData>($"{{\"FontColor\": {fontColorJson}}}");
        }

        private static void AssertColor(Color expected, Color actual)
        {
            const float tolerance = 0.002f;
            Assert.AreEqual(expected.r, actual.r, tolerance, "r");
            Assert.AreEqual(expected.g, actual.g, tolerance, "g");
            Assert.AreEqual(expected.b, actual.b, tolerance, "b");
            Assert.AreEqual(expected.a, actual.a, tolerance, "a");
        }
    }
}
