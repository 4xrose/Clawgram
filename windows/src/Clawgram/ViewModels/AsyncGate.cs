using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Clawgram.ViewModels;

internal sealed class AsyncGate(Func<int> capacity)
{
	private readonly object _lock = new object();

	private readonly LinkedList<TaskCompletionSource> _waiters = new LinkedList<TaskCompletionSource>();

	private int _running;

	public async Task WaitAsync(CancellationToken ct)
	{
		TaskCompletionSource tcs;
		LinkedListNode<TaskCompletionSource> node;
		lock (_lock)
		{
			if (_running < Math.Max(1, capacity()))
			{
				_running++;
				return;
			}
			tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			node = _waiters.AddLast(tcs);
		}
		using (ct.Register(() =>
		{
			lock (_lock)
			{
				if (node.List == null)
				{
					return;
				}
				_waiters.Remove(node);
			}
			tcs.TrySetCanceled(ct);
		}))
		{
			await tcs.Task;
		}
	}

	public void Release()
	{
		lock (_lock)
		{
			_running--;
			while (true)
			{
				LinkedListNode<TaskCompletionSource> first = _waiters.First;
				if (first != null && _running < Math.Max(1, capacity()))
				{
					_waiters.RemoveFirst();
					_running++;
					first.Value.TrySetResult();
					continue;
				}
				break;
			}
		}
	}
}
