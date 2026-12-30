using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Globalization;
using System.Runtime.Serialization;

namespace EasyReasy.Commands.Tests
{
    [TestClass]
    public class ArgumentTypesTests
    {
        private enum Status
        {
            [EnumMember(Value = "in-progress")]
            InProgress,

            Done,
        }

        [TestMethod]
        [DataRow("1234567.89", true)]
        [DataRow("-1", true)]
        [DataRow("1,5", false)]
        [DataRow("1e3", false)]
        public void NumberTryConvert_PlainDecimalOrNot_TakesThePlainDecimalAlone(string text, bool fits)
        {
            Assert.AreEqual(fits, ArgumentTypes.Number.TryConvert(text, out decimal value));
            Assert.AreEqual(fits ? decimal.Parse(text, CultureInfo.InvariantCulture) : 0m, value);
        }

        [TestMethod]
        [DataRow("-5", true, false)]
        [DataRow("5", true, true)]
        [DataRow("5.5", false, false)]
        [DataRow("99999999999", false, false)]
        public void WholeNumberAndDigitsTryConvert_WithOrWithoutASign_DifferOnlyInTheSign(string text, bool isWholeNumber, bool isDigits)
        {
            Assert.AreEqual(isWholeNumber, ArgumentTypes.WholeNumber.TryConvert(text, out _));
            Assert.AreEqual(isDigits, ArgumentTypes.Digits.TryConvert(text, out _));
        }

        [TestMethod]
        [DataRow("2026-09-30", true)]
        [DataRow("2026-9-30", false)]
        [DataRow("30/09/2026", false)]
        public void DateTryConvert_IsoDateOrNot_TakesTheIsoDateAlone(string text, bool fits)
        {
            Assert.AreEqual(fits, ArgumentTypes.Date.TryConvert(text, out DateOnly value));
            Assert.AreEqual(fits ? new DateOnly(2026, 9, 30) : default, value);
        }

        [TestMethod]
        [DataRow("2026-09-01T08:00:00+02:00", "2026-09-01T06:00:00Z")]
        [DataRow("2026-09-01T08:00:00.5-05:00", "2026-09-01T13:00:00.5Z")]
        [DataRow("2026-09-01T08:00:00Z", "2026-09-01T08:00:00Z")]
        [DataRow("2026-09-01T08:00:00.25Z", "2026-09-01T08:00:00.25Z")]
        public void TimestampTryConvert_WithItsOffset_IsThatInstant(string text, string expectedUtc)
        {
            Assert.IsTrue(ArgumentTypes.Timestamp.TryConvert(text, out DateTimeOffset value));
            Assert.AreEqual(DateTimeOffset.Parse(expectedUtc, CultureInfo.InvariantCulture), value);
        }

        [TestMethod]
        [DataRow("2026-09-01T08:00:00")]
        [DataRow("2026-09-01")]
        public void TimestampTryConvert_WithoutAnOffset_DoesNotFit(string text)
        {
            Assert.IsFalse(ArgumentTypes.Timestamp.TryConvert(text, out _));
        }

        [TestMethod]
        [DataRow("true", true, true)]
        [DataRow("false", true, false)]
        [DataRow("True", false, false)]
        [DataRow("yes", false, false)]
        public void TrueOrFalseTryConvert_ThoseWordsOrOthers_TakesThoseWordsAlone(string text, bool fits, bool expected)
        {
            Assert.AreEqual(fits, ArgumentTypes.TrueOrFalse.TryConvert(text, out bool value));
            Assert.AreEqual(expected, value);
        }

        [TestMethod]
        public void OneOf_EnumWithSpellings_TakesThoseAndListsThem()
        {
            ArgumentType<Status> type = ArgumentTypes.OneOf<Status>();

            Assert.IsTrue(type.TryConvert("in-progress", out Status status));
            Assert.AreEqual(Status.InProgress, status);
            Assert.IsFalse(type.TryConvert("InProgress", out _));
            Assert.AreEqual("one of in-progress, Done", type.Expected);
            Assert.AreEqual("in-progress", EnumNames.Of(Status.InProgress));
        }

        [TestMethod]
        public void Select_ToAnotherType_ConvertsWhatFitsAndRefusesTheSame()
        {
            ArgumentType<double> type = ArgumentTypes.Number.Select(number => (double)number);

            Assert.IsTrue(type.TryConvert("1234567.89", out double value));
            Assert.AreEqual(1234567.89, value);
            Assert.IsFalse(type.TryConvert("1,5", out _));
            Assert.AreEqual(ArgumentTypes.Number.Expected, type.Expected);
        }

        [TestMethod]
        [DataRow("scan.pdf", "application/pdf")]
        [DataRow("/some/dir/PHOTO.JPG", "image/jpeg")]
        [DataRow("report.docx", "application/octet-stream")]
        [DataRow("report", "application/octet-stream")]
        public void ContentTypesForPath_KnownOrUnknownExtension_IsItsTypeOrTheFallback(string path, string expected)
        {
            Assert.AreEqual(expected, ContentTypes.ForPath(path));
        }
    }
}
