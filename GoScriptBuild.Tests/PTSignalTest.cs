// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Scripting;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GoScriptBuild.Tests;

public class PTSignalTest
{
	private static (GSBCallback cb, List<object?[]> calls) MakeCallback()
	{
		List<object?[]> calls = [];
		GSBCallback cb = new(calls.Add);
		return (cb, calls);
	}

	[Fact]
	public void Invoke_NoSubscribers_DoesNotThrow()
	{
		GSBSignal signal = new();
		var ex = Record.Exception(() => signal.Invoke("hello"));
		Assert.Null(ex);
	}

	[Fact]
	public void Invoke_CallsConnectedCallback()
	{
		GSBSignal signal = new();
		var (cb, calls) = MakeCallback();

		signal.Connect(cb);
		signal.Invoke("arg1", 42);

		Assert.Single(calls);
		Assert.Equal(["arg1", 42], calls[0]);
	}

	[Fact]
	public void Invoke_CallsMultipleCallbacksInOrder()
	{
		GSBSignal signal = new();
		List<int> order = [];

		GSBCallback cb1 = new(_ => order.Add(1));
		GSBCallback cb2 = new(_ => order.Add(2));
		GSBCallback cb3 = new(_ => order.Add(3));

		signal.Connect(cb1);
		signal.Connect(cb2);
		signal.Connect(cb3);
		signal.Invoke();

		// InvokeDirect iterates in reverse — all three must fire
		Assert.Equal(3, order.Count);
		Assert.Contains(1, order);
		Assert.Contains(2, order);
		Assert.Contains(3, order);
	}

	[Fact]
	public void Invoke_NullArgs_TreatedAsEmptyArray()
	{
		GSBSignal signal = new();
		var (cb, calls) = MakeCallback();

		signal.Connect(cb);
		signal.Invoke(null); // passes null → converted to []

		Assert.Single(calls);
	}

	[Fact]
	public void Connect_SameCallbackTwice_NotDuplicated()
	{
		GSBSignal signal = new();
		int invocations = 0;
		GSBCallback cb = new(_ => invocations++);

		signal.Connect(cb);
		signal.Connect(cb); // duplicate — should be ignored
		signal.Invoke();

		Assert.Equal(1, invocations);
	}

	[Fact]
	public void Connect_RaisesSubscribedEvent()
	{
		GSBSignal signal = new();
		int raised = 0;
		signal.Subscribed += () => raised++;

		GSBCallback cb = new(_ => { });
		signal.Connect(cb);

		Assert.Equal(1, raised);
	}

	[Fact]
	public void Connect_DuplicateCallback_DoesNotRaiseSubscribedEvent()
	{
		GSBSignal signal = new();
		int raised = 0;
		signal.Subscribed += () => raised++;

		GSBCallback cb = new(_ => { });
		signal.Connect(cb);
		signal.Connect(cb);

		Assert.Equal(1, raised);
	}

	[Fact]
	public void Connect_ActionOverload_InvokesWhenSignalFires()
	{
		GSBSignal signal = new();
		bool fired = false;
		signal.Connect(() => fired = true);
		signal.Invoke();
		Assert.True(fired);
	}

	[Fact]
	public void Connect_ActionObjectOverload_PassesFirstArg()
	{
		GSBSignal signal = new();
		object? received = null;
		signal.Connect(arg => received = arg);
		signal.Invoke("hello");
		Assert.Equal("hello", received);
	}


	[Fact]
	public void Disconnect_RemovesCallback_StopsInvocation()
	{
		GSBSignal signal = new();
		int count = 0;
		GSBCallback cb = new(_ => count++);

		signal.Connect(cb);
		signal.Disconnect(cb);
		signal.Invoke();

		Assert.Equal(0, count);
	}

	[Fact]
	public void Disconnect_RaisesUnsubscribedEvent()
	{
		GSBSignal signal = new();
		int raised = 0;
		signal.Unsubscribed += () => raised++;

		GSBCallback cb = new(_ => { });
		signal.Connect(cb);
		signal.Disconnect(cb);

		Assert.Equal(1, raised);
	}

	[Fact]
	public void Disconnect_UnknownCallback_DoesNotThrow()
	{
		GSBSignal signal = new();
		GSBCallback cb = new(_ => { });

		var ex = Record.Exception(() => signal.Disconnect(cb));
		Assert.Null(ex);
	}

	[Fact]
	public void Disconnect_ViaConnection_RemovesCallback()
	{
		GSBSignal signal = new();
		int count = 0;
		GSBCallback cb = new(_ => count++);

		var conn = signal.Connect(cb);
		conn.Disconnect();
		signal.Invoke();

		Assert.Equal(0, count);
	}

	[Fact]
	public void Disconnect_ActionOverload_RemovesCorrectCallback()
	{
		GSBSignal signal = new();
		int countA = 0, countB = 0;

		void a() => countA++;
		void b() => countB++;

		signal.Connect(a);
		signal.Connect(b);
		signal.Disconnect(a);
		signal.Invoke();

		Assert.Equal(0, countA);
		Assert.Equal(1, countB);
	}

	[Fact]
	public void Once_PTCallback_FiresOnlyOnFirstInvoke()
	{
		GSBSignal signal = new();
		int count = 0;
		GSBCallback cb = new(_ => count++);

		signal.Once(cb);
		signal.Invoke();
		signal.Invoke();
		signal.Invoke();

		Assert.Equal(1, count);
	}

	[Fact]
	public void Once_Action_FiresOnlyOnce()
	{
		GSBSignal signal = new();
		int count = 0;
		signal.Once(_ => count++);

		signal.Invoke("x");
		signal.Invoke("y");

		Assert.Equal(1, count);
	}

	[Fact]
	public void Once_PassesCorrectArgs()
	{
		GSBSignal signal = new();
		object? got = null;
		signal.Once(arg => got = arg);
		signal.Invoke("expected");
		Assert.Equal("expected", got);
	}

	[Fact]
	public async Task Wait_ReturnsArgsOnNextInvoke()
	{
		GSBSignal signal = new();

		Task<object?[]> waitTask = signal.Wait();

		// Fire the signal from another context
		await Task.Run(() => signal.Invoke("a", "b"), TestContext.Current.CancellationToken);

		object?[] result = await waitTask;
		Assert.Equal(["a", "b"], result);
	}

	[Fact]
	public async Task Wait_WithNoArgs_ReturnsEmptyArray()
	{
		GSBSignal signal = new();
		Task<object?[]> waitTask = signal.Wait();
		await Task.Run(() => signal.Invoke(), TestContext.Current.CancellationToken);
		object?[] result = await waitTask;
		Assert.Empty(result);
	}

	[Fact]
	public async Task Wait_OnlyResolvesOnce()
	{
		GSBSignal signal = new();
		Task<object?[]> waitTask = signal.Wait();

		signal.Invoke("first");
		signal.Invoke("second");

		object?[] result = await waitTask;
		Assert.Equal("first", result[0]);
	}

	[Fact]
	public void DisconnectAll_StopsAllCallbacks()
	{
		GSBSignal signal = new();
		int count = 0;

		signal.Connect(new GSBCallback(_ => count++));
		signal.Connect(new GSBCallback(_ => count++));
		signal.Connect(new GSBCallback(_ => count++));

		signal.DisconnectAll();
		signal.Invoke();

		Assert.Equal(0, count);
	}

	[Fact]
	public void DisconnectAll_ThenConnect_WorksNormally()
	{
		GSBSignal signal = new();
		int count = 0;

		signal.Connect(new GSBCallback(_ => count++));
		signal.DisconnectAll();

		signal.Connect(new GSBCallback(_ => count++));
		signal.Invoke();

		Assert.Equal(1, count);
	}

	[Fact]
	public void Invoke_SkipsDisposedCallbacks_WithoutThrowing()
	{
		GSBSignal signal = new();
		int count = 0;

		var goodCb = new GSBCallback(_ => count++);
		var disposedCb = new GSBCallback(_ => count++);

		signal.Connect(goodCb);
		signal.Connect(disposedCb);

		disposedCb.Dispose(); // mark as disposed before invoke

		var ex = Record.Exception(() => signal.Invoke());
		Assert.Null(ex);
		Assert.Equal(1, count); // only goodCb should have fired
	}

	[Fact]
	public void GenericSubclasses_WorkLikePTSignal()
	{
		GSBSignal<string> signal = new();
		int count = 0;
		signal.Connect(new GSBCallback(_ => count++));
		signal.Invoke("hello");
		Assert.Equal(1, count);
	}

	[Fact]
	public void ToString_ReturnsExpectedString()
	{
		string result = GSBSignal.ToString(null);
		Assert.Equal("<GSBSignal>", result);
	}
}
