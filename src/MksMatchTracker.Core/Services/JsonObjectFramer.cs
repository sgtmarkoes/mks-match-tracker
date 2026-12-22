using System.Text;

namespace MksMatchTracker.Core.Services;

/// <summary>
/// Reassembles concatenated JSON objects from the Stats API TCP stream.
/// TCP is a byte stream: one read can contain partial objects or several objects.
/// </summary>
public sealed class JsonObjectFramer
{
    private const int MaxBufferBytes = 4 * 1024 * 1024;

    private readonly List<byte> _buffer = new();
    private int _scanPos;
    private int _objectStart = -1;
    private int _depth;
    private bool _inString;
    private bool _escape;

    public IReadOnlyList<string> Append(ReadOnlySpan<byte> data)
    {
        var messages = new List<string>();
        foreach (byte b in data)
        {
            _buffer.Add(b);
        }

        if (_buffer.Count > MaxBufferBytes)
        {
            Reset();
            _buffer.Clear();
            throw new InvalidDataException("Stats API message exceeded the framing buffer limit.");
        }

        while (true)
        {
            bool found = false;

            for (; _scanPos < _buffer.Count; _scanPos++)
            {
                byte b = _buffer[_scanPos];

                if (_depth == 0)
                {
                    if (b == (byte)'{')
                    {
                        _objectStart = _scanPos;
                        _depth = 1;
                        _inString = false;
                        _escape = false;
                    }

                    continue;
                }

                if (_inString)
                {
                    if (_escape)
                    {
                        _escape = false;
                    }
                    else if (b == (byte)'\\')
                    {
                        _escape = true;
                    }
                    else if (b == (byte)'"')
                    {
                        _inString = false;
                    }

                    continue;
                }

                if (b == (byte)'"')
                {
                    _inString = true;
                }
                else if (b == (byte)'{')
                {
                    _depth++;
                }
                else if (b == (byte)'}')
                {
                    _depth--;
                    if (_depth == 0)
                    {
                        int length = _scanPos - _objectStart + 1;
                        byte[] bytes = _buffer.GetRange(_objectStart, length).ToArray();
                        messages.Add(Encoding.UTF8.GetString(bytes));

                        _buffer.RemoveRange(0, _scanPos + 1);
                        Reset();
                        found = true;
                        break;
                    }
                }
            }

            if (!found)
            {
                break;
            }
        }

        return messages;
    }

    private void Reset()
    {
        _scanPos = 0;
        _objectStart = -1;
        _depth = 0;
        _inString = false;
        _escape = false;
    }
}
