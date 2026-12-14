using System.Text;

namespace Mags.Tests;

/// <summary>
/// The app's log for a test that reads it while the app's threads write it: each write and each read takes one lock,
/// so that a read never meets a write inside the text (#636). A <see cref="StringWriter"/> locks neither, and
/// <see cref="Mags.Logging.AppLog"/> locks only its own writes. The text stays readable after the log disposes it.
/// </summary>
internal sealed class LogText : TextWriter
{
    private readonly StringBuilder _text = new();
    private readonly Lock _lock = new();

    public override Encoding Encoding => Encoding.Unicode;

    public override void Write(char value)
    {
        lock (_lock)
        {
            _text.Append(value);
        }
    }

    public override void Write(char[] buffer, int index, int count)
    {
        lock (_lock)
        {
            _text.Append(buffer, index, count);
        }
    }

    public override void Write(ReadOnlySpan<char> buffer)
    {
        lock (_lock)
        {
            _text.Append(buffer);
        }
    }

    public override void Write(string? value)
    {
        lock (_lock)
        {
            _text.Append(value);
        }
    }

    public override void WriteLine(ReadOnlySpan<char> buffer)
    {
        lock (_lock)
        {
            _text.Append(buffer).Append(CoreNewLine);
        }
    }

    public override void WriteLine(string? value)
    {
        lock (_lock)
        {
            _text.Append(value).Append(CoreNewLine);
        }
    }

    public override string ToString()
    {
        lock (_lock)
        {
            return _text.ToString();
        }
    }
}
