using System;
using System.Collections.Generic;
using Serilog;

namespace HexIDE.IDE;

public class EventBus : IEventBus
{
    private readonly Lock handlersLock = new();
    private readonly Dictionary<Type, List<BaseHandler>> handlers = new Dictionary<Type, List<BaseHandler>>();

    public void Publish<T>(T @event) where T : IEvent
    {
        BaseHandler[]? handlers;
        lock (handlersLock)
        {
            handlers = this.handlers.TryGetValue(typeof(T), out var list) ? list.ToArray() : null;
        }

        if (handlers is not null)
        {
            Log.Debug("EventBus: Publishing {EventType} to {HandlerCount} handler(s)", typeof(T).Name, handlers.Length);
            for (var index = handlers.Length - 1; index >= 0; index--)
            {
                var handler = (Handler<T>)handlers[index];
                try
                {
                    handler.Execute(@event);
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Unhandled exception in EventBus handler for {EventType}", typeof(T).Name);
                }
            }
        }
        else
        {
            Log.Debug("EventBus: Publishing {EventType} — no subscribers", typeof(T).Name);
        }
    }

    public IDisposable Subscribe<T>(Action<T> action) where T : IEvent
    {
        Handler<T> handler;
        int count;
        lock (handlersLock)
        {
            if (!handlers.TryGetValue(typeof(T), out var list))
            {
                list = handlers[typeof(T)] = new List<BaseHandler>();
            }
            handler = new Handler<T>(handlersLock, list, action);
            list.Add(handler);
            count = list.Count;
        }
        Log.Debug("EventBus: Subscribed to {EventType} (now {Count} handler(s))", typeof(T).Name, count);
        return handler;
    }

    private abstract class BaseHandler : System.IDisposable
    {
        public abstract void Dispose();
    }

    private class Handler<T> : BaseHandler where T : IEvent
    {
        private readonly Lock handlersLock;
        private List<BaseHandler>? list;
        // A publication can still hold this handler in its snapshot after disposal.
        private volatile Action<T>? action;

        public Handler(Lock handlersLock, List<BaseHandler> list, Action<T> action)
        {
            this.handlersLock = handlersLock;
            this.list = list;
            this.action = action;
        }

        public void Execute(T @event)
        {
            action?.Invoke(@event);
        }

        public override void Dispose()
        {
            lock (handlersLock)
            {
                action = null;
                list?.Remove(this);
                list = null;
            }
        }
    }
}
