using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Serialization;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// A field's value in a body, keeping what a generated model read it as. A model reads each field with one call.
    /// </summary>
    internal sealed class ReadValueNode : IParseNode
    {
        private readonly IParseNode _inner;

        public ReadValueNode(IParseNode inner)
        {
            _inner = inner;
        }

        /// <summary>
        /// What the model read; null when it could not read the value.
        /// </summary>
        public object? Value { get; private set; }

        public Action<IParsable>? OnBeforeAssignFieldValues
        {
            get => _inner.OnBeforeAssignFieldValues;
            set => _inner.OnBeforeAssignFieldValues = value;
        }

        public Action<IParsable>? OnAfterAssignFieldValues
        {
            get => _inner.OnAfterAssignFieldValues;
            set => _inner.OnAfterAssignFieldValues = value;
        }

        public IParseNode? GetChildNode(string identifier) => _inner.GetChildNode(identifier);

        public string? GetStringValue() => Keep(_inner.GetStringValue());

        public bool? GetBoolValue() => Keep(_inner.GetBoolValue());

        public byte? GetByteValue() => Keep(_inner.GetByteValue());

        public sbyte? GetSbyteValue() => Keep(_inner.GetSbyteValue());

        public int? GetIntValue() => Keep(_inner.GetIntValue());

        public long? GetLongValue() => Keep(_inner.GetLongValue());

        public float? GetFloatValue() => Keep(_inner.GetFloatValue());

        public double? GetDoubleValue() => Keep(_inner.GetDoubleValue());

        public decimal? GetDecimalValue() => Keep(_inner.GetDecimalValue());

        public Guid? GetGuidValue() => Keep(_inner.GetGuidValue());

        public DateTimeOffset? GetDateTimeOffsetValue() => Keep(_inner.GetDateTimeOffsetValue());

        public TimeSpan? GetTimeSpanValue() => Keep(_inner.GetTimeSpanValue());

        public Date? GetDateValue() => Keep(_inner.GetDateValue());

        public Time? GetTimeValue() => Keep(_inner.GetTimeValue());

        public byte[]? GetByteArrayValue() => Keep(_inner.GetByteArrayValue());

        public T? GetEnumValue<T>()
            where T : struct, Enum => Keep(_inner.GetEnumValue<T>());

        public T GetObjectValue<T>(ParsableFactory<T> factory)
            where T : IParsable => Keep(_inner.GetObjectValue(factory));

        // Lists, since a model reads one once and the check then once more.
        public IEnumerable<T> GetCollectionOfPrimitiveValues<T>() => Keep(_inner.GetCollectionOfPrimitiveValues<T>().ToList());

        public IEnumerable<T?> GetCollectionOfEnumValues<T>()
            where T : struct, Enum => Keep(_inner.GetCollectionOfEnumValues<T>().ToList());

        public IEnumerable<T> GetCollectionOfObjectValues<T>(ParsableFactory<T> factory)
            where T : IParsable => Keep(_inner.GetCollectionOfObjectValues(factory).ToList());

        private T Keep<T>(T value)
        {
            Value = value;
            return value;
        }
    }
}
