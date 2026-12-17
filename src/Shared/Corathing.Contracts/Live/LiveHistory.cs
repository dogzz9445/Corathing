namespace Corathing.Contracts.Live;

/// <summary>
/// 최근 N개 값을 담는 고리 버퍼. 잠금이 없으므로 한 스레드에서만 쓴다.
/// </summary>
public sealed class LiveHistory<T>
{
    private T[] _buffer;
    private int _start;

    public LiveHistory(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _buffer = new T[capacity];
    }

    public int Capacity => _buffer.Length;

    public int Count { get; private set; }

    public void Add(T value)
    {
        if (Count < _buffer.Length)
        {
            _buffer[(_start + Count) % _buffer.Length] = value;
            Count++;
        }
        else
        {
            _buffer[_start] = value;
            _start = (_start + 1) % _buffer.Length;
        }
    }

    /// <summary>
    /// 오래된 값부터 최신 값 순서로 복사한다.
    /// </summary>
    public T[] ToArray()
    {
        var result = new T[Count];
        for (var i = 0; i < Count; i++)
            result[i] = _buffer[(_start + i) % _buffer.Length];
        return result;
    }

    /// <summary>
    /// 용량을 바꾼다. 줄어들면 최신 값만 남긴다.
    /// </summary>
    public void Resize(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        if (capacity == _buffer.Length)
            return;
        var values = ToArray();
        _buffer = new T[capacity];
        _start = 0;
        Count = 0;
        foreach (var value in values.Skip(Math.Max(0, values.Length - capacity)))
            Add(value);
    }

    public void Clear()
    {
        Array.Clear(_buffer);
        _start = 0;
        Count = 0;
    }
}
