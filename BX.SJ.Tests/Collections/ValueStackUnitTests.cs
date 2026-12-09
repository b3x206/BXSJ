using BX.SJ.Collections;
using System.Collections;

namespace BX.SJ.Tests.Collections;

[TestClass]
public sealed class ValueStackUnitTests
{
    static void IsValidHandle(SJValueStack<int>.Handle handle)
    {
        Assert.IsTrue(handle.IsValid);
        Assert.IsFalse(handle.IsStub);
    }
    static void HandleValueEquals(SJValueStack<int>.Handle handle, int expected)
    {
        IsValidHandle(handle);
        Assert.AreEqual(expected, handle.Value);
    }
    static void IsStubHandle(SJValueStack<int>.Handle h)
    {
        Assert.IsFalse(h.IsValid);
        Assert.IsTrue(h.IsStub);
        Assert.AreEqual(default, h.Value);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void Stack()
    {
        const int Value = 1;
        var ints = SJValueStack<int>.Create();

        // ----
        // Handles
        ints.Push(Value);
        Assert.AreEqual(1, ints.Count);
        Assert.IsTrue(ints.HasAny);
        HandleValueEquals(ints.Peek(), Value);

        ints.Push();
        Assert.AreEqual(2, ints.Count);
        Assert.IsTrue(ints.HasAny);
        HandleValueEquals(ints.Peek(), default);

        // Order is reversed
        HandleValueEquals(ints.Pop(), default);
        Assert.AreEqual(1, ints.Count);
        Assert.IsTrue(ints.HasAny);

        HandleValueEquals(ints.Pop(), Value);
        Assert.AreEqual(0, ints.Count);
        Assert.IsFalse(ints.HasAny);

        // ----
        // Raw ints
        ints.PushValue(Value);
        Assert.AreEqual(1, ints.Count);
        Assert.IsTrue(ints.HasAny);
        Assert.AreEqual(Value, ints.PeekValue());

        ints.PushValue();
        Assert.AreEqual(2, ints.Count);
        Assert.IsTrue(ints.HasAny);
        Assert.AreEqual(default, ints.PeekValue());

        // Order is reversed
        Assert.AreEqual(default, ints.PopValue());
        Assert.AreEqual(1, ints.Count);
        Assert.IsTrue(ints.HasAny);

        Assert.AreEqual(Value, ints.PopValue());
        Assert.AreEqual(0, ints.Count);
        Assert.IsFalse(ints.HasAny);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void HandleInvalidation()
    {
        const int Value = 1;
        var ints = SJValueStack<int>.Create();

        var handle = ints.Push(Value);
        var poppedHandle = ints.Pop();

        Assert.IsTrue(poppedHandle.IsValid);
        Assert.IsFalse(poppedHandle.IsStub);
        Assert.AreEqual(Value, poppedHandle.Value);

        Assert.IsFalse(handle.IsValid);
        Assert.IsFalse(handle.IsStub);
        Assert.AreEqual(default, handle.Value);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void HandleCheckedAt()
    {
        const int Value = 1;
        var ints = SJValueStack<int>.CreateWithCapacity(1);

        IsStubHandle(SJValueStack<int>.Handle.At(ref ints, 0));
        IsStubHandle(SJValueStack<int>.Handle.Stub());
        IsValidHandle(ints.Push(Value));
        IsValidHandle(SJValueStack<int>.Handle.At(ref ints, 0));

        // Rare case where ints has been resized
        var h = ints.Pop();
        ints.Capacity = 0;
        Assert.IsFalse(h.IsValid);
        Assert.IsFalse(h.IsStub);
        Assert.AreEqual(default, h.Value);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void StackDefaultConfig()
    {
        SJValueStack<int> ints = default;

        HandleValueEquals(ints.Push(0), 0);
        HandleValueEquals(ints.Push(1), 1);
        HandleValueEquals(ints.Push(2), 2);
        HandleValueEquals(ints.Push(3), 3);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void StackSetCount()
    {
        SJValueStack<int> ints = SJValueStack<int>.CreateWithCapacity(8); // Capacity must be >= 2
        const int Value = 1;

        _ = ints.Push();

        // ----
        // Shrink
        var h2 = ints.Push();
        ref int h2Value = ref h2.Value;
        h2Value = Value;

        // Directly
        ints.Count = 1;
        IsValidHandle(h2);
        ints.Count = 2;

        ints.SetCount(1, invalidate: false, reset: false);
        IsValidHandle(h2);
        ints.SetCount(2, invalidate: false, reset: false);

        // Invalidate version
        ints.SetCount(1, invalidate: true, reset: false);
        Assert.IsFalse(h2.IsValid);
        Assert.AreEqual(Value, h2Value);
        ints.Count = 2;

        // Clear value
        h2 = ints.Push(reset: false);
        ints.SetCount(1, invalidate: false, reset: true);
        IsValidHandle(h2);
        Assert.AreEqual(default, h2Value);
        ints.Count = 2;

        // ----
        // Grow
        _ = ints.Push();
        var h3 = ints.Pop();
        ref int h3Value = ref h3.Value;
        h3Value = Value;

        // Directly
        ints.Count = 3;
        IsValidHandle(h3);
        ints.Count = 2;

        ints.SetCount(3, invalidate: false, reset: false);
        IsValidHandle(h3);
        ints.SetCount(2, invalidate: false, reset: false);

        // Version
        ints.SetCount(3, invalidate: true, reset: false);
        Assert.IsFalse(h3.IsValid);
        Assert.AreEqual(Value, h3Value);
        ints.Count = 2;

        // Clear
        ints.SetCount(3, invalidate: false, reset: true);
        Assert.AreEqual(default, h3Value);
        ints.Count = 2;
    }

    // May be useful if I stop being stubborn
    //[TestMethod]
    //[Timeout(TestTimeouts.Short)]
    //public void StackIEnumerableBreaksOnModify()
    //{
    //    // All methods modifying the collection (and thus must update version)
    //    // !! : ValueStack's enumerator has a snapshot of size and what-not. It is best to check the version element-wise or just ignore the GetEnumerator's modifiability.
    //    // * Set count
    //    // * Push
    //    // * Pop
    //    // * Clear
    //    // Technically modifying, but not needed to break
    //    // * Set capacity (T is passed by copy in IEnumerable<out T>)

    //    ValueStack<int> ints = ValueStack<int>.CreateWithCapacity(8);
    //    ints.Push();
    //    int startCount = ints.Count;

    //    foreach (var v in ints) ints.Count = ints.Count;               // Setting the same count must not throw
    //    ints.Count = startCount;
    //    foreach (var v in ints) ints.SetCount(ints.Count, true, true); // Setting the same count must not throw
    //    ints.Count = startCount;
    //    Assert.Throws<InvalidOperationException>(() => { foreach (var v in ints) ints.SetCount(startCount + 1, true, true); });
    //    ints.Count = startCount;
    //    Assert.Throws<InvalidOperationException>(() => { foreach (var v in ints) ints.Count = startCount + 1; });
    //    ints.Count = startCount;

    //    Assert.Throws<InvalidOperationException>(() => { foreach (var v in ints) ints.Push(); });
    //    ints.Count = startCount;
    //    Assert.Throws<InvalidOperationException>(() => { foreach (var v in ints) ints.Pop(); });
    //    ints.Count = startCount;
    //    Assert.Throws<InvalidOperationException>(() => { foreach (var v in ints) ints.PushValue(); });
    //    ints.Count = startCount;
    //    Assert.Throws<InvalidOperationException>(() => { foreach (var v in ints) ints.PopValue(); });
    //    ints.Count = startCount;

    //    foreach (var v in ints) ints.Peek();        // Peeking is RO
    //    foreach (var v in ints) ints.PeekValue();   // Peeking is RO

    //    foreach (var v in ints) ints.Capacity *= 2; // Modifying capacity does not throw (because the array value is by ref and shouldn't modify outside of size)
    //}

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void StackCapacity()
    {
        const int MaxSize = 16;
        SJValueStack<int> ints = SJValueStack<int>.Create(8, MaxSize);

        // Capacity can shrink if no borrowed value exists.
        ints.Capacity -= 1;

        // Capacity can only grow if a borrowed value exists.
        // Note : Handle is the only safe way to interact in this case.
        ints.Push();
        Assert.Throws<InvalidOperationException>(() => ints.Capacity -= 1);
        ints.Capacity += 1;

        // Capacity is clamped between 0 and maxSize
        ints.Count = 0;
        ints.Capacity = -1;
        Assert.AreEqual(0, ints.Capacity);
        ints.Capacity = MaxSize + 1;
        Assert.AreEqual(MaxSize, ints.Capacity);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void HandleRenew()
    {
        SJValueStack<int> ints = SJValueStack<int>.CreateWithCapacity(1);

        var h1 = ints.Push();
        ints.Push();

        Assert.IsFalse(h1.IsValid);
        h1 = h1.Renew(ref ints);
        Assert.IsTrue(h1.IsValid);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void HandleRenewWithoutVersion()
    {
        SJValueStack<int> ints = SJValueStack<int>.CreateWithCapacity(1);

        var h1 = ints.Push();
        ints.Push();

        // Version may be modified. This is only safe if you are saving the
        // state of stack or something within another implicit stack.
        Assert.IsFalse(h1.IsValid);
        h1 = h1.Renew(ref ints);
        Assert.IsTrue(h1.IsValid);
    }
    // Somewhat of a bad idea. Handle should be reacquired.
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void HandleRenewWithVersion()
    {
        SJValueStack<int> ints = SJValueStack<int>.CreateWithCapacity(1);

        var h1 = ints.Push();
        ints.Push();

        // Version is modified because the owner has it's array changed
        Assert.IsFalse(h1.IsValid);
        ints.Pop();
        ints.Pop();
        ints.Push();

        // You can also renew with the version, although that means that the value is new.
        // If the handle value isn't being used, this may cause stale versions.
        h1 = h1.Renew(ref ints, false);
        Assert.IsFalse(h1.IsValid);

        h1 = h1.Renew(ref ints, true);
        Assert.IsTrue(h1.IsValid);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(16)]
    public void StackClear(int count)
    {
        static void LastValueEquals(SJValueStack<int> vs, int count, int equals)
        {
            for (int i = 0; i < count; i++)
            {
                vs.Push(reset: false);
            }
            Assert.AreEqual(equals, vs.Peek().Value);
        }

        var vs = SJValueStack<int>.Create();
        for (int i = 0; i < count; i++) vs.Push(i);
        vs.Clear(resetValues: true);
        LastValueEquals(vs, count, default);

        // This could assume that Clear works properly, so recreate the vs instead of calling Clear.
        vs = SJValueStack<int>.Create();
        for (int i = 0; i < count; i++) vs.Push(i);
        vs.Clear(resetValues: false);
        LastValueEquals(vs, count, count - 1);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void OutOfBoundsPopPushPeek()
    {
        const int Value = 1;
        var ints = SJValueStack<int>.CreateWithMaxSize(maxSize: 1);
        Assert.AreEqual(1, ints.Capacity);
        ints.Push(Value);

        IsStubHandle(ints.Push(Value));
        IsStubHandle(ints.Push());

        ints.Pop();
        IsStubHandle(ints.Pop());

        // Peek into empty must return stub
        IsStubHandle(ints.Peek());

        ints.PushValue(Value);
        Assert.AreEqual(default, ints.PushValue(Value));
        Assert.AreEqual(default, ints.PushValue());

        ints.Pop();
        Assert.AreEqual(default, ints.PopValue());

        // Peek into empty must return stub
        Assert.AreEqual(default, ints.PeekValue());

        // OOB reads must fail
        ints.Push(Value);
        Assert.AreEqual(default, ints[int.MinValue]);
        Assert.AreEqual(default, ints[-1]);
        Assert.AreEqual(default, ints[int.MaxValue]);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(0)]
    [DataRow(SJValueStack<int>.DefaultStackSize * 2)]
    public void PushGrows(int maxSize)
    {
        var ints = new SJValueStack<int>(capacity: SJValueStack<int>.DefaultStackSize, maxSize: maxSize);

        switch (maxSize)
        {
            case <= 0:
                int startingCapacity = ints.Capacity;
                for (int i = 0; ints.Capacity == startingCapacity; i++)
                {
                    ints.Push();
                    Assert.IsLessThanOrEqualTo(
                        startingCapacity, i, "Exceeded expected size, Capacity reflects that the stack didn't resize"
                    );
                }
                break;

            default:
                for (int i = 0; i <= maxSize; i++)
                {
                    if (i >= maxSize)
                    {
                        IsStubHandle(ints.Push());
                        IsStubHandle(ints.Push(1));
                    }
                    else
                    {
                        ints.Push();
                    }
                }
                break;
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(1)]
    [DataRow(16)]
    public void StackIEnumerable(int expectedCount)
    {
        var ints = SJValueStack<int>.Create();
        for (int i = 0; i < expectedCount; i++) ints.Push();

        int c = 0;
        foreach (int v in ints)
        {
            Assert.AreEqual(default, v);
            c++;
        }
        Assert.AreEqual(expectedCount, c);

        c = 0;
        foreach (object v in (IEnumerable)ints)
        {
            // default is boxed, so cast v to int
            Assert.AreEqual(default, (int)v);
            c++;
        }
        Assert.AreEqual(expectedCount, c);

        c = 0;
        for (int i = 0; i < ints.Count; i++, c++)
        {
            Assert.AreEqual(default, ints[i]);
        }
        Assert.AreEqual(expectedCount, c);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(1)]
    [DataRow(16)]
    public void ValueKeptOnNonClearPush(int count)
    {
        if (count <= 0) throw new ArgumentException("Count must be larger than 0", nameof(count));

        const int Value = 1;
        var ints = SJValueStack<int>.Create();
        for (int i = 0; i < count; i++)
        {
            ints.Push(Value);
        }

        ints.Pop();
        ints.Push(reset: false);
        Assert.AreEqual(Value, ints.Peek().Value);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(16)]
    public void StackCopyTo(int count)
    {
        if (count <= 0) throw new ArgumentException("Count must be larger than 0", nameof(count));

        const int Value = 3;
        foreach (var baseClass in new bool[] { true, false })
        {
            int[] a = new int[count];
            var s = SJValueStack<int>.Create();
            for (int i = 0; i < count; i++) s.Push(Value);

            if (!baseClass) s.CopyTo(a, 0);
            else s.CopyTo((Array)a, 0);
            Assert.ContainsAll(Enumerable.Repeat(Value, count), a);
            Array.Fill(a, default);

            if (!baseClass) Assert.Throws<ArgumentNullException>(() => s.CopyTo((int[]?)null, 0));
            else Assert.Throws<ArgumentNullException>(() => s.CopyTo((Array?)null, 0));
            if (!baseClass) Assert.Throws<ArgumentOutOfRangeException>(() => s.CopyTo(a, -1));
            else Assert.Throws<ArgumentOutOfRangeException>(() => s.CopyTo((Array)a, -1));
            if (!baseClass) Assert.Throws<ArgumentOutOfRangeException>(() => s.CopyTo(a, a.Length + 1));
            else Assert.Throws<ArgumentOutOfRangeException>(() => s.CopyTo((Array)a, a.Length + 1));
            if (!baseClass) Assert.Throws<ArgumentException>(() => s.CopyTo(a, 1));
            else Assert.Throws<ArgumentException>(() => s.CopyTo((Array)a, 1));

            a = new int[a.Length + 1];
            if (!baseClass) s.CopyTo(a, 1);
            else s.CopyTo((Array)a, 1);
            Assert.ContainsAll(Enumerable.Repeat(Value, count), a.AsSpan(1).ToArray());
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(16)]
    public void StackCopyToOther(int count)
    {
        const int Value = -1;
        foreach (bool containOne in new bool[] { true, false })
        {
            SJValueStack<int> s = default;
            SJValueStack<int> s2 = default;
            if (containOne) s2.Push(Value);

            for (int i = 0; i < count; i++) s.Push(i);
            s.CopyTo(ref s2);

            if (containOne) Assert.AreSequenceEqual(Enumerable.Concat([Value], s), s2);
            else Assert.AreSequenceEqual(s, s2);
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(16)]
    public void StackCopyToOtherWithAction(int count)
    {
        const int Value = -1;
        foreach (bool containOne in new bool[] { true, false })
        {
            SJValueStack<int> s = default;
            SJValueStack<int> s2 = default;
            if (containOne) s2.Push(Value);

            for (int i = 0; i < count; i++) s.Push(i);
            s.CopyTo(ref s2, (from, ref target) => target = from + Value);
            var sView = s.Select(from => from + Value);

            if (containOne) Assert.AreSequenceEqual(Enumerable.Concat([Value], sView), s2);
            else Assert.AreSequenceEqual(sView, s2);
        }
    }

    [TestMethod]
    public void StackCopyToWithNullAction()
    {
        const int Value = -1;
        SJValueStack<int> s = default;
        SJValueStack<int> s2 = default;
        s2.Push(Value);

        Assert.Throws<ArgumentNullException>(() => s.CopyTo(ref s2, action: null));
    }

    [TestMethod]
    public void StackHashCode()
    {
        var s1 = new SJValueStack<int>();
        s1.Push();

        var s2 = new SJValueStack<int>();
        s2.Push(1);

        var s3 = SJValueStack<int>.Create();

        SJValueStack<int> s4 = default;

        Assert.AreAllDistinct([s1.GetHashCode(), s2.GetHashCode(), s3.GetHashCode(), s4.GetHashCode()]);
    }
}
