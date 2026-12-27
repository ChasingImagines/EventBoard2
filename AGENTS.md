# EventBoard 2 for AI agents

Channels are typed ScriptableObject events that remember their last value. They live inside `ChannelGroup` assets and are named `Group/Channel`, such as `Player/Health`. Do not edit those `.asset` files as text; use the commands or the C# API below.

## Commands

Requires the Unity CLI (`unity`), the package `com.unity.pipeline` 1.1.0 or newer in the project, and an Editor that has the project open.

```sh
unity command eventboard <command> --project-path <project>
```

| Command | Arguments |
|---|---|
| `list` | `--search` |
| `types` | |
| `create` | `--channel --type`, optional `--default --saved --description --folder` |
| `update` | `--channel`, optional `--default --saved --description` |
| `rename` | `--channel --name` |
| `delete` | `--channel`, then `--dry-run true` to see what uses it or `--confirm true` to delete |
| `export` | `--search --output-path` |
| `import` | `--csv` or `--file`, optional `--dry-run --folder` |
| `assign` | `--channel --object --component --field`; the scene must be open and is not saved |
| `references` | `--channel`; searches saved files only |
| `listeners` | `--channel`; who is connected right now, play mode only. Use it first when an event has no effect: rows with `listening` false hold the channel but have not subscribed |
| `raise` | `--channel --value`; play mode only |

A refused command exits with 2 and says how to correct the call.

Values are JSON: `100`, `true`, `text`, `{"x":1,"y":2}`. The default of a `GameObject` or `Transform` channel is an asset path. A channel of type `signal` has no value.

## Many channels at once

For more than one or two channels, use a single `import` instead of repeated `create` and `update` calls:

```csv
channel,type,default,saved,description
Player/Health,int,100,true,"Current health, raised by Player"
Player/Died,signal,,,Raised once when health reaches 0
Player/Spawn,Vector2,"{""x"":0,""y"":2}",,
```

- `channel` is required, and `type` for new channels. Leave out columns you do not want to change.
- An empty `default` or `saved` cell changes nothing. An empty `description`, or an empty `default` of a string channel, clears it.
- To rename, export first, keep the `id` column and change the name.
- Channels that are not listed are kept. Import never deletes, changes a type or moves a channel to another group.
- If any row is invalid, nothing changes and every problem is reported with its line number.

## Without the CLI

The same operations are public Editor API in `Yasin.EventBoard2.Editor`: `ChannelAutomation.List`, `Create`, `Update`, `Rename`, `Delete`, `Assign`, `FindReferences`, `Listeners`, `Raise`, and `ChannelTable.Export` and `Import`. Invalid input throws `ArgumentException`.

## Writing game code

```csharp
[SerializeField] private Channel<int> health;   // SignalChannel for events without a value

private Subscription _subscription;

private void OnEnable() => _subscription = health.Subscribe(Show, replay: true);
private void OnDisable() => _subscription.Dispose();
```

- `Raise(value)` stores and notifies, `Set(value)` only if the value changed, `Value` reads.
- Reference channels through serialized fields. There is no lookup by name at runtime.
- Declare fields as `Channel<int>`, not `IntChannel`.
- Do not modify a class or list held by a channel; raise a new instance.
- For another type, create `QuestChannel.cs` containing `public sealed class QuestChannel : Yasin.EventBoard2.Channel<Quest> { }`.

After adding a field, let Unity recompile before calling `assign`.
