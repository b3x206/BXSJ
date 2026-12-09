using System.Diagnostics.CodeAnalysis;

namespace BX.SJ.Tests;

internal readonly struct ValueResult<T>
{
    private readonly T? _value;
    private readonly Exception? _err;
    public readonly bool IsOk => _err is null;
    public readonly bool GetError([NotNullWhen(true)] out Exception? err)
    {
        if (IsOk)
        {
            err = null;
            return false;
        }

        err = _err!;
        return true;
    }

    private ValueResult(T? v)
    {
        _value = v;
        _err = null;
    }
    private ValueResult(Exception err)
    {
        _value = default;
        _err = err;
    }

    public readonly T? Unwrap()
    {
        if (_err is not null) throw _err;
        return _value;
    }
    public readonly T? TryUnwrap(T? fallback = default)
    {
        if (!IsOk)
        {
            if (fallback is string s)
            {
                const string ErrTk = "{error}";
                int errorPattern = s.IndexOf(ErrTk);
                if (errorPattern >= 0)
                {
                    fallback = (T)(object)$"{s[0..errorPattern]}{_err}{s[(errorPattern + ErrTk.Length)..]}";
                }
            }
            return fallback;
        }

        return _value;
    }
    public readonly bool TryUnwrap(out T? v)
    {
        if (!IsOk)
        {
            v = default;
            return false;
        }
        v = _value;
        return true;
    }
    public static ValueResult<T> Ok(T? value) => new(value);
    public static ValueResult<T> Err(Exception e) => new(e);
    public static ValueResult<T> Try<TSelf>(TSelf s, Func<TSelf, T?> f)
    {
        try
        {
            return Ok(f(s));
        }
        catch (Exception e)
        {
            return Err(e);
        }
    }
    public static ValueResult<T> Try(Func<T> f)
    {
        try
        {
            return Ok(f());
        }
        catch (Exception e)
        {
            return Err(e);
        }
    }
}
