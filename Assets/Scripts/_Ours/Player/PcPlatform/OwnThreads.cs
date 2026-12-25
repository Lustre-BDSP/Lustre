using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PcPlatform
{
    /// <summary>A task scheduler with threads of its own, gone when it is disposed. For work that keeps data per thread
    /// ([ThreadStatic], ThreadLocal): on the shared thread pool those threads outlive the work, and with them everything their
    /// per-thread data reaches. Work started here runs its Parallel loops here too (they take TaskScheduler.Current, and
    /// MaximumConcurrencyLevel caps them), so the thread count also bounds how many run at once. Disposing lets the queued tasks
    /// finish, then joins the threads.</summary>
    public sealed class OwnThreads : TaskScheduler, IDisposable
    {
        readonly BlockingCollection<Task> queue = new BlockingCollection<Task>();
        readonly Thread[] threads;
        int disposed;

        public OwnThreads(int count, string name)
        {
            threads = new Thread[Math.Max(1, count)];
            int started = 0;
            try
            {
                for (; started < threads.Length; started++)
                {
                    threads[started] = new Thread(() => { foreach (var t in queue.GetConsumingEnumerable()) TryExecuteTask(t); })
                        { IsBackground = true, Name = name + " " + started };
                    threads[started].Start();
                }
            }
            catch (Exception)
            {
                // a thread that could not start: the ones that did end, then the error as it is
                queue.CompleteAdding();
                for (int i = 0; i < started; i++) threads[i].Join();
                queue.Dispose();
                disposed = 1;
                throw;
            }
        }

        /// <summary>Runs <paramref name="action"/> on these threads and waits for it.</summary>
        public void Run(Action action)
        {
            var task = new Task(action);
            task.Start(this);
            task.GetAwaiter().GetResult();                                  // (its exception as it is)
        }

        public override int MaximumConcurrencyLevel => threads.Length;
        protected override void QueueTask(Task task) => queue.Add(task);
        // inline only on these threads: a task waited for elsewhere must not run on (and leave data on) that thread
        protected override bool TryExecuteTaskInline(Task task, bool wasPreviouslyQueued) =>
            Array.IndexOf(threads, Thread.CurrentThread) >= 0 && TryExecuteTask(task);
        protected override IEnumerable<Task> GetScheduledTasks() => queue.ToArray();

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            queue.CompleteAdding();
            foreach (var t in threads) t.Join();
            queue.Dispose();
        }
    }
}
