# EventBoard 2

[Türkçe](README.tr.md)

Typed event channels for Unity that remember their last value.

![Pressing Damage and Heal in the game updates the health bar and the channel value in the EventBoard window](Documentation~/images/demo.gif)

Systems talk through shared channel assets instead of referencing each other. The player raises `Health`; the health bar listens to `Health`; neither knows the other exists. Because a channel keeps its last value, a menu that opens later can read the current state without asking anyone.

- **No setup.** Channels are ordinary `ScriptableObject` references, so there is no registry, manager object or `Resources` folder.
- **Type-safe.** `Channel<int>` only accepts integers, in code and in the Inspector.
- **Allocation-free** raising, reading and subscribing with a cached delegate.
- **Predictable.** Listeners can subscribe, unsubscribe and raise from inside a callback, and all of them see values in the same order.
- **Saveable.** Marked channels are written to and restored from JSON.

## Installation

In the Package Manager choose **Add package from disk…** and select `package.json`, or add the repository through **Add package from git URL…**.

Declared for Unity 2022.3 and newer. Tested with Unity 6000.3.

## Quick start

1. Create a group with **Create > EventBoard 2 > Channel Group** and add an `int` channel named `Health`.
2. Reference it from any component. The **+** button next to the field can also create the channel for you.

   ![Creating a Health channel with the + button of an empty field](Documentation~/images/create-channel.gif)

```csharp
using UnityEngine;
using Yasin.EventBoard2;

public class Player : MonoBehaviour
{
    [SerializeField] private Channel<int> health;

    public void TakeDamage(int amount) => health.Raise(health.Value - amount);
}
```

```csharp
using UnityEngine;
using UnityEngine.UI;
using Yasin.EventBoard2;

public class HealthBar : MonoBehaviour
{
    [SerializeField] private Channel<int> health;
    [SerializeField] private Slider slider;

    private Subscription _subscription;

    private void OnEnable() => _subscription = health.Subscribe(Show, replay: true);
    private void OnDisable() => _subscription.Dispose();

    private void Show(int value) => slider.value = value;
}
```

`replay: true` calls back immediately with the current value.

## Channels

| Member | Effect |
|---|---|
| `Raise(value)` | Store the value and notify |
| `Set(value)` | The same, but only if the value changed |
| `SetSilently(value)` | Store without notifying |
| `Value` | Last value, or the default from the asset |
| `ResetValue()` | Return to the default |
| `Subscribe(callback)` | Listen, with or without a value parameter |

`SignalChannel` is an event without a value: `Raise()` and `Subscribe(callback)`.

Runtime values never modify the asset. If `T` is a class or a list, treat the value as read-only and raise a new instance to change it.

### Ending subscriptions

- Dispose the returned `Subscription`, or call `Unsubscribe` with the same method.
- Collect several with `subscription.AddTo(bag)` and dispose the `SubscriptionBag`.
- A subscription also ends when the object that owns the callback is destroyed. For a lambda that captures local variables, pass the owner: `Subscribe(callback, owner: this)`.

Disabled objects keep receiving events, so unsubscribe in `OnDisable` if you subscribe in `OnEnable`.

### Raising from inside a listener

If a listener raises the channel it is listening to, `Value` changes immediately and the notification follows after the current one has reached everyone. No listener is left with an outdated value.

### Your own types

Add an empty class in a file of the same name:

```csharp
// QuestChannel.cs
public sealed class QuestChannel : Yasin.EventBoard2.Channel<Quest> { }
```

It then appears in every menu, and fields can be declared as `Channel<Quest>`. `Quest` must be `[Serializable]` to have an editable default.

Included: `int`, `float`, `bool`, `string`, `Vector2`, `Vector3`, `Color`, `GameObject`, `Transform`.

## Saving

Enable **Saved** on a channel, then:

```csharp
string json = Board.ExportJson();
bool success = Board.ImportJson(json);
```

- Channels are matched by an internal id, so renaming them does not break save files.
- Listeners are notified after every channel has been restored.
- Channels still at their default are not written. Saved channels missing from the file return to their default.
- Values for channels that are not loaded yet are kept and applied when they load.

`Board.ResetValues(keepSaved: true)` clears temporary state, for example between levels.

`JsonUtility` is used by default. For dictionaries, nullables or properties, install `com.unity.nuget.newtonsoft-json` and set `Board.Serializer = new NewtonsoftValueSerializer();` at startup. The two formats are not interchangeable, so choose one before shipping.

## Editor window

**Tools > EventBoard 2**

**Monitor** shows values, listeners and raise counts in play mode, and can raise any channel with a value you enter.

![Entering a value in the Monitor tab and raising it changes the health bar in the game](Documentation~/images/monitor.gif)

Select a channel to see who is connected to it:

![Selecting a channel, expanding a group of 50 enemies and clicking one to select it in the scene](Documentation~/images/listeners.gif)

- **Listeners** shows the class, method and object, for components and ScriptableObjects alike. Clones share one entry such as `Enemy.OnAlarm ×50`, which expands to the individual objects. Click an object to select it.
- **Connected but not listening** shows components and ScriptableObjects that hold the channel but have not subscribed, and whether they are disabled. When an event has no effect, look here first.
- A listener count in orange means that the channel was raised while nobody was listening.

**References** searches saved scenes, prefabs and assets, including scenes that are not open. It lists where channels are used, which are unused and which files point to deleted channels.

![Searching the project and locating a scene that uses the Health channel](Documentation~/images/references.gif)

## Bulk editing and AI agents

The **CSV** menu of the window exports every channel to one table and imports it again. Use it to add, rename and adjust many channels at once in a spreadsheet or with an AI. The import lists its changes before applying them, never deletes channels, and changes nothing if a row is invalid.

```csv
channel,type,default,saved,description
Player/Health,int,100,true,Current health
Player/Died,signal,,,Raised once when health reaches 0
```

Values are written as in JSON: `true`, `1.5`. In Excel, open the file through **Data > From Text/CSV** and import every column as text, so that Excel does not reformat them.

With `com.unity.pipeline` installed, the same operations are available on the command line:

```sh
unity command eventboard list
unity command eventboard import --file channels.csv --dry-run true
```

Editor scripts can call `ChannelAutomation` and `ChannelTable` directly. [AGENTS.md](AGENTS.md) describes all of it in a form meant for AI agents; point yours to that file.

## Limitations

- Main thread only.
- The type of an existing channel cannot be changed. Delete it and create a new one.
- With Addressables or AssetBundles, keep each channel group in a single bundle. Duplicated groups become separate channels.
- References requires the default *Force Text* asset serialization.

## Coming from EventBoard

This is a new package with its own namespace and asset format. Both can be installed side by side; there is no automatic migration.

| EventBoard | EventBoard 2 |
|---|---|
| `EventKey<int>` | `Channel<int>` |
| `EventKey<VoidSignal>` | `SignalChannel` |
| `Publish`, `Raise` | `Raise` |
| `PublishIfChanged` | `Set` |
| `SetState(value)` | `SetSilently(value)` |
| `Subscribe(owner, callback, replayLatest: true)` | `Subscribe(callback, owner, replay: true)` |
| `EventBoard.ExportStateJson()` | `Board.ExportJson()` |

Linux player, Mono, Unity 6000.3, best of 15 runs, in nanoseconds per call:

| | EventBoard | EventBoard 2 |
|---|---|---|
| Read `Value` | 4.6 | 1.8 |
| Raise, no listeners | 26.5 | 3.3 |
| Raise, 1 listener | 59 | 19 |
| Raise, 10 listeners | 346 | 113 |
| Raise, 100 listeners | 3098 | 962 |

## License

[MIT](LICENSE.md)
