using System.Diagnostics.CodeAnalysis;

namespace BX.SJ.Tests;

// If you would like to be explicit with the errors
// These cannot be pattern matched like the new union types, but is fine.
// You can just unwrap() maxx
internal readonly struct Result<T, E> where E : Exception
{
    private readonly T? _value;
    private readonly E? _err;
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

    private Result(T? v)
    {
        _value = v;
        _err = null;
    }
    private Result(E err)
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
    public static Result<T, E> Ok(T? value) => new(value);
    public static Result<T, E> Err(E e) => new(e);
    public static Result<T, E> Try<TSelf>(TSelf s, Func<TSelf, T?> f)
        where TSelf : allows ref struct
    {
        try
        {
            return Ok(f(s));
        }
        catch (E e)
        {
            return Err(e);
        }
    }
    public static Result<T, E> Try(Func<T> f)
    {
        try
        {
            return Ok(f());
        }
        catch (E e)
        {
            return Err(e);
        }
    }
}

// Or don't care what the error is (it's error :thumbs_up:)
internal readonly struct Result<T>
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

    private Result(T? v)
    {
        _value = v;
        _err = null;
    }
    private Result(Exception err)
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
    public static Result<T> Ok(T? value) => new(value);
    public static Result<T> Err(Exception e) => new(e);
    public static Result<T> Try<TSelf>(TSelf s, Func<TSelf, T?> f)
        where TSelf : allows ref struct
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
    public static Result<T> Try(Func<T> f)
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
