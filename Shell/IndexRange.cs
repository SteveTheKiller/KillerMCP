namespace System;

// .NET Framework lacks the two types the compiler needs for text[..5] and list[^1], which the shared KillerUI files use.
internal readonly struct Index
{
    private readonly int _value;
    public Index(int value, bool fromEnd = false) => _value = fromEnd ? ~value : value;
    public static Index Start => new(0);
    public static Index End => new(0, true);
    public int GetOffset(int length) => _value < 0 ? length - ~_value : _value;
    public static implicit operator Index(int value) => new(value);
}

internal readonly struct Range
{
    public Range(Index start, Index end) { Start = start; End = end; }
    public Index Start { get; }
    public Index End { get; }
    public static Range StartAt(Index start) => new(start, Index.End);
    public static Range EndAt(Index end) => new(Index.Start, end);
    public static Range All => new(Index.Start, Index.End);
}
