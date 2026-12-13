using Threshold.Core.Models.Bluetooth;
namespace Threshold.Core.Bluetooth;

public sealed class BTCommandQueue
{
    private readonly object _gate = new();
    private readonly LinkedList<BTCommand> _commands = new();

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _commands.Count;
            }
        }
    }

    public void Enqueue(BTCommand command, bool priority = false)
    {
        ArgumentNullException.ThrowIfNull(command);

        var queuedCommand = command with { Data = command.Data.ToArray() };

        lock (_gate)
        {
            var existing = FindNode(command.CommandID);

            if (existing is not null)
            {
                if (priority && existing != _commands.First)
                {
                    _commands.Remove(existing);
                    _commands.AddFirst(queuedCommand);

                    return;
                }

                existing.Value = queuedCommand;

                return;
            }

            if (priority)
            {
                _commands.AddFirst(queuedCommand);

                return;
            }

            _commands.AddLast(queuedCommand);
        }
    }

    public bool TryDequeue(out BTCommand? command)
    {
        lock (_gate)
        {
            if (_commands.First is null)
            {
                command = null;

                return false;
            }

            command = _commands.First.Value;

            _commands.RemoveFirst();

            return true;
        }
    }

    public bool Contains(string commandID)
    {
        lock (_gate)
        {
            return FindNode(commandID) is not null;
        }
    }

    public bool Remove(string commandID)
    {
        lock (_gate)
        {
            var node = FindNode(commandID);

            if (node is null)
            {
                return false;
            }

            _commands.Remove(node);

            return true;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _commands.Clear();
        }
    }

    private LinkedListNode<BTCommand>? FindNode(string commandID)
    {
        if (commandID == "unknown")
        {
            return null;
        }

        for (var node = _commands.First; node is not null; node = node.Next)
        {
            if (node.Value.CommandID == commandID)
            {
                return node;
            }
        }

        return null;
    }
}
