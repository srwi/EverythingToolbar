using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Media;
using System.Windows.Threading;

namespace EverythingToolbar.Icons
{
    public static class IconLoader
    {
        private enum RequestKind
        {
            Icon,
            Preview,
        }

        private readonly record struct Request(WeakReference<ResultImages> Item, RequestKind Kind, bool UseThumbnail);

        private const int WorkerCount = 2;
        private const int MaxBacklog = 128;

        private static readonly object Gate = new();
        private static readonly LinkedList<Request> Backlog = new();
        private static readonly List<(ResultImages Item, RequestKind Kind, ImageSource Image)> CompletedBatch = new();
        private static Dispatcher? CurrentDispatcher;
        private static bool FlushScheduled;
        private static bool WorkersStarted;

        // Must be called from the UI thread (the dispatcher is captured on first use)
        public static void Enqueue(ResultImages item, bool useThumbnail)
        {
            EnqueueRequest(new Request(new WeakReference<ResultImages>(item), RequestKind.Icon, useThumbnail));
        }

        // Must be called from the UI thread (the dispatcher is captured on first use)
        public static void EnqueuePreview(ResultImages item)
        {
            EnqueueRequest(new Request(new WeakReference<ResultImages>(item), RequestKind.Preview, false));
        }

        private static void EnqueueRequest(Request request)
        {
            lock (Gate)
            {
                CurrentDispatcher ??= Dispatcher.CurrentDispatcher;

                if (!WorkersStarted)
                {
                    WorkersStarted = true;
                    for (int i = 0; i < WorkerCount; i++)
                    {
                        Thread thread = new(WorkerLoop)
                        {
                            IsBackground = true,
                            Name = "IconLoader",
                            Priority = ThreadPriority.BelowNormal,
                        };
                        // SHGetFileInfo and shell icon/thumbnail handlers (e.g. InternetShortcut for .url files) require STA COM.
                        thread.SetApartmentState(ApartmentState.STA);
                        thread.Start();
                    }
                }

                Backlog.AddFirst(request);

                while (Backlog.Count > MaxBacklog)
                    Backlog.RemoveLast();

                Monitor.Pulse(Gate);
            }
        }

        private static void WorkerLoop()
        {
            while (true)
            {
                Request request;
                lock (Gate)
                {
                    while (Backlog.Count == 0)
                        Monitor.Wait(Gate);

                    request = Backlog.First!.Value;
                    Backlog.RemoveFirst();
                }

                if (!request.Item.TryGetTarget(out ResultImages? item))
                    continue;

                ImageSource? image = null;
                try
                {
                    image = request.Kind switch
                    {
                        RequestKind.Icon => item.LoadRefinedIcon(request.UseThumbnail),
                        RequestKind.Preview => item.LoadRefinedPreviewImage(),
                        _ => null,
                    };
                }
                catch
                {
                    // The row keeps its extension-based icon; never kill the worker
                }

                if (image == null)
                    continue;

                lock (Gate)
                {
                    CompletedBatch.Add((item, request.Kind, image));

                    if (!FlushScheduled)
                    {
                        FlushScheduled = true;
                        CurrentDispatcher!.BeginInvoke(FlushCompleted, DispatcherPriority.Background);
                    }
                }
            }
        }

        private static void FlushCompleted()
        {
            List<(ResultImages Item, RequestKind Kind, ImageSource Image)> batch;
            lock (Gate)
            {
                batch = new List<(ResultImages, RequestKind, ImageSource)>(CompletedBatch);
                CompletedBatch.Clear();
                FlushScheduled = false;
            }

            foreach ((ResultImages item, RequestKind kind, ImageSource image) in batch)
            {
                if (kind == RequestKind.Preview)
                    item.ApplyRefinedPreviewImage(image);
                else
                    item.ApplyRefinedIcon(image);
            }
        }
    }
}
