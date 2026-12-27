# EventBoard 2

[English](README.md)

Unity oyunları için event'ler ve ortak değerler. Bir script değişikliği duyurur, istediğiniz kadar script buna tepki verir ve hiçbiri diğerini tanımak zorunda kalmaz.

![Oyunda Damage ve Heal düğmelerine basınca can barı ve EventBoard penceresindeki kanal değeri birlikte değişiyor](Documentation~/images/demo.gif)

## Nedir?

Oyuncu hasar aldığında can barı, görev listesi ve müzik bunu bilmek ister. Oyuncu her birini tek tek çağırırsa hepsine bağımlı olur, birini kaldırmak diğerlerini bozar. EventBoard'da oyuncu değişikliği bir **kanaldan** duyurur, ilgilenen dinler:

```csharp
// Paket olmadan oyuncu herkesi tanır
healthBar.Show(health);
questLog.OnHealthChanged(health);
music.OnHealthChanged(health);

// Paketle oyuncu yalnızca kanalı tanır
health.Raise(newHealth);
```

Bilmeniz gereken yalnızca iki şey var:

- **Kanal**, `Health` gibi tek bir bilgiyi taşır ve `int` gibi bir tipi vardır. Asset olduğu için farklı sahnelerdeki ve prefab'lardaki script'ler aynı kanalı paylaşabilir. `Died` gibi değer taşımayan kanala sinyal denir.
- **Channel Group**, `Player` gibi ilgili kanalları içeren asset'tir.

Sıradan bir event'ten farklı olarak kanal **son değerini hatırlar**. Sonradan açılan bir menü güncel canı kimseye sormadan okuyabilir.

Yönetici nesne ya da kayıt gerektirmez, yalnızca doğru tipte değer kabul eder, haber verirken bellek ayırmaz ve [işaretli kanalları](#kaydetme) JSON'a kaydedebilir.

## Kurulum

Package Manager'da **Add package from git URL…** seçip şunu girin:

```
https://github.com/ChasingImagines/EventBoard2.git#1.1.0
```

Unity 2022.3 ve üzeri için tanımlanmıştır. Unity 6000.3 ile test edilmiştir.

## Nasıl kullanılır?

**1. Kanalı oluşturun.** **Create > EventBoard 2 > Channel Group** ile bir grup oluşturun ve `Health` adında bir `int` kanalı ekleyin.

**2. Değişikliği duyurun.**

```csharp
using UnityEngine;
using Yasin.EventBoard2;

public class Player : MonoBehaviour
{
    [SerializeField] private Channel<int> health;

    public void TakeDamage(int amount) => health.Raise(health.Value - amount);
}
```

**3. Başka bir script'te dinleyin.**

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

`replay: true`, callback'i güncel değerle hemen çağırır.

**4. Kanalı Inspector'dan seçin**, iki bileşende de aynısını. Liste yalnızca alanın tipine uyan kanalları gösterir.

![Health alanına listeden Player/Health, Died alanına arayarak Player/Died seçiliyor](Documentation~/images/select-channel.gif)

Kanal henüz yoksa **+** düğmesi Inspector'dan çıkmadan oluşturur:

![Boş bir alanın + düğmesiyle Health kanalı oluşturma](Documentation~/images/create-channel.gif)

## Kanallar

| Üye | Etkisi |
|---|---|
| `Raise(value)` | Değeri saklar ve haber verir |
| `Set(value)` | Aynısı, ama yalnızca değer değiştiyse |
| `SetSilently(value)` | Haber vermeden saklar |
| `Value` | Son değer, yoksa asset'teki varsayılan |
| `ResetValue()` | Varsayılana döner |
| `Subscribe(callback)` | Değer parametresiyle veya parametresiz dinler |

`SignalChannel` değer taşımayan event'tir: `Raise()` ve `Subscribe(callback)`.

Çalışma anındaki değerler asset'i değiştirmez. `T` bir sınıf veya listeyse değeri salt okunur kabul edin, değiştirmek için yeni bir nesneyle `Raise` çağırın.

### Aboneliği sonlandırma

- Dönen `Subscription` üzerinde `Dispose` çağırın veya aynı metotla `Unsubscribe` kullanın.
- Birden fazlasını `subscription.AddTo(bag)` ile toplayıp `SubscriptionBag`'i `Dispose` edin.
- Callback'in sahibi olan obje yok edildiğinde de abonelik biter. Yerel değişken yakalayan lambda'larda sahibi belirtin: `Subscribe(callback, owner: this)`.

Devre dışı objeler event almaya devam eder. `OnEnable` içinde abone oluyorsanız `OnDisable` içinde çıkın.

### Dinleyici içinden haber verme

Bir dinleyici dinlediği kanala yeniden yazarsa `Value` hemen değişir, bildirim ise mevcut değer herkese ulaştıktan sonra gönderilir. Hiçbir dinleyici eski değerde kalmaz.

### Kendi tipleriniz

Aynı adlı bir dosyaya boş bir sınıf ekleyin:

```csharp
// QuestChannel.cs
public sealed class QuestChannel : Yasin.EventBoard2.Channel<Quest> { }
```

Sınıf tüm menülerde görünür, alanlar `Channel<Quest>` olarak tanımlanabilir. Varsayılan değerin düzenlenebilmesi için `Quest` `[Serializable]` olmalıdır.

Hazır gelenler: `int`, `float`, `bool`, `string`, `Vector2`, `Vector3`, `Color`, `GameObject`, `Transform`.

## Kaydetme

Kanalda **Saved** seçeneğini açın, sonra:

```csharp
string json = Board.ExportJson();
bool success = Board.ImportJson(json);
```

- Kanallar dahili bir kimlikle eşleşir, yeniden adlandırmak kayıt dosyalarını bozmaz.
- Dinleyicilere tüm kanallar geri yüklendikten sonra haber verilir.
- Varsayılan değerindeki kanallar yazılmaz. Dosyada bulunmayan kayıtlı kanallar varsayılana döner.
- Henüz yüklenmemiş kanalların değerleri saklanır ve kanal yüklenince uygulanır.

`Board.ResetValues(keepSaved: true)` geçici durumu temizler, örneğin bölümler arasında.

Varsayılan olarak `JsonUtility` kullanılır. Dictionary, nullable veya property için `com.unity.nuget.newtonsoft-json` paketini kurup başlangıçta `Board.Serializer = new NewtonsoftValueSerializer();` atayın. İki biçim birbirinin yerine geçmez, oyunu yayımlamadan önce birini seçin.

## Editor penceresi

**Tools > EventBoard 2**

**Monitor**, play mode'da değerleri, dinleyicileri ve çağrı sayılarını gösterir; girdiğiniz değerle istediğiniz kanala haber verebilir.

![Monitor sekmesinde girilen değer gönderilince oyundaki can barı değişiyor](Documentation~/images/monitor.gif)

Bir kanalı seçince ona kimlerin bağlı olduğunu görürsünüz:

![Bir kanalı seçip 50 düşmanlık grubu açma ve birine tıklayıp sahnede seçme](Documentation~/images/listeners.gif)

- **Listeners**, sınıfı, metodu ve objeyi gösterir; component'ler ve ScriptableObject'ler birlikte listelenir. Klonlar `Enemy.OnAlarm ×50` gibi tek satırda toplanır, satır açılınca objeler tek tek listelenir. Objeye tıklayınca sahnede seçilir.
- **Connected but not listening**, kanalı alanında taşıyan ama abone olmamış component ve ScriptableObject'leri gösterir, kapalı olanları belirtir. Bir event çalışmıyorsa önce buraya bakın.
- Turuncu dinleyici sayısı, kanala kimse dinlemezken haber verildiğini gösterir.

**References**, açık olmayan sahneler dahil kayıtlı sahne, prefab ve asset'leri tarar. Kanalların nerede kullanıldığını, kullanılmayanları ve silinmiş kanallara işaret eden dosyaları listeler.

![Projede arama yapıp Health kanalını kullanan sahneyi bulma](Documentation~/images/references.gif)

## Toplu düzenleme ve yapay zekâ

Penceredeki **CSV** menüsü tüm kanalları tek bir tabloya aktarır ve geri alır. Böylece çok sayıda kanalı bir hesap tablosunda veya yapay zekâ ile tek seferde ekleyebilir, yeniden adlandırabilir ve ayarlayabilirsiniz. İçe aktarma, değişiklikleri uygulamadan önce listeler, hiçbir kanalı silmez ve hatalı satır varsa hiçbir şeyi değiştirmez.

```csv
channel,type,default,saved,description
Player/Health,int,100,true,Güncel can
Player/Died,signal,,,Can 0 olunca bir kez gönderilir
```

Değerler JSON'daki gibi yazılır: `true`, `1.5`. Excel'in bunları değiştirmemesi için dosyayı **Veri > Metinden/CSV'den** ile açın ve tüm sütunları metin olarak alın.

`com.unity.pipeline` kuruluysa aynı işlemler komut satırından da yapılabilir:

```sh
unity command eventboard list
unity command eventboard import --file channels.csv --dry-run true
```

Editor script'leri `ChannelAutomation` ve `ChannelTable` sınıflarını doğrudan çağırabilir. [AGENTS.md](AGENTS.md) bunların tamamını yapay zekâ için anlatır (İngilizce); kullandığınız yapay zekâyı bu dosyaya yönlendirin.

## Sınırlamalar

- Yalnızca ana thread'de kullanılabilir.
- Var olan bir kanalın tipi değiştirilemez, silip yenisini oluşturun.
- Addressables veya AssetBundle kullanıyorsanız her grubu tek bir bundle'da tutun. Kopyalanan gruplar ayrı kanallara dönüşür.
- References, varsayılan *Force Text* asset serileştirmesini gerektirir.

## İlk EventBoard'dan farkları

Bu, [EventBoard](https://github.com/ChasingImagines/EventBoard) paketinin kendi namespace'i ve asset biçimiyle baştan yazılmış halidir. İkisi yan yana kurulabilir, otomatik geçiş aracı yoktur.

| | EventBoard | EventBoard 2 |
|---|---|---|
| Kanal nedir? | Gruptaki bir kayıt, `EventKey` ile bulunur | Doğrudan referans verilen bir asset |
| Proje kurulumu | Bütün grupları listeleyen, baştan yüklenen bir registry | Yok |
| Kendi tipleriniz | Bir payload sınıfı | Boş bir sınıf |
| Toplu düzenleme | – | CSV ve komut satırı |

### Kodda

| EventBoard | EventBoard 2 |
|---|---|
| `EventKey<int>` | `Channel<int>` |
| `EventKey<VoidSignal>` | `SignalChannel` |
| `Publish`, `Raise` | `Raise` |
| `PublishIfChanged` | `Set` |
| `SetState(value)` | `SetSilently(value)` |
| `Subscribe(owner, callback, replayLatest: true)` | `Subscribe(callback, owner, replay: true)` |
| `EventBoard.ExportStateJson()` | `Board.ExportJson()` |

### Performans

Linux build, Mono, Unity 6000.3, 15 turun en iyisi, çağrı başına nanosaniye:

| | EventBoard | EventBoard 2 |
|---|---|---|
| `Value` okuma | 4,6 | 1,8 |
| Raise, dinleyici yok | 26,5 | 3,3 |
| Raise, 1 dinleyici | 59 | 19 |
| Raise, 10 dinleyici | 346 | 113 |
| Raise, 100 dinleyici | 3098 | 962 |

## Lisans

[MIT](LICENSE.md)
