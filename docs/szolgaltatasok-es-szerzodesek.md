# Szolgáltatások és szerződések a TFM-Accounting és a TFM-Manager közös rendszerében

**Tervezési jegyzet · 2026. december 13.** A leírt üzleti gyakorlat a tervezés alapja. Az entitásnevek és a jövőbeli működés javaslatok. A dokumentum nem jelent végrehajtott adatbázis-módosítást.

## Cél és jelenlegi gyakorlat

A szerződésből legyen visszakereshető, hogy melyik saját cég milyen szolgáltatást vállalt, melyik partnernek, melyik ingatlanban és milyen időszakra. A TFM-Manager munkaszervezése és teljesítésnyilvántartása, valamint a TFM-Accounting számlázási ajánlásai ugyanarra a szerződéses szolgáltatásra hivatkozzanak. A korábbi számlák a törzsadatok előkészítését segítik. A kimutatások másodlagosak.

Jelenleg szolgáltatástípusonként külön szerződés készül. Egy társasháznál a takarítás és a portaszolgálat külön szerződés akkor is, ha mindkettőt ugyanaz a cég végzi. Különböző saját cégek is szerződhetnek ugyanazzal a házzal. A partner és a saját cég együtt ezért nem azonosít egy szerződést.

## Mit kell külön nyilvántartani?

| Fogalom | Szerep a közös rendszerben |
| --- | --- |
| Szerződés (`Contract`) | A szerződő saját cég, a partner, a szerződés azonosítója, hatálya, módosításai és dokumentumai. |
| Ingatlan (`Property`) | A szolgáltatás helyszíne. A partner a szerződő fél, a helyszínt külön kell azonosítani. |
| Szolgáltatástípus (`ServiceType`) | Közös tevékenység, például takarítás vagy portaszolgálat. |
| Szerződéses szolgáltatás (`ContractService`) | A konkrét vállalás a szerződés, típus és helyszín kapcsolatával. Ide tartozik az elszámolási egység, gyakoriság, díjtörténet, szünetelés, teljesítésigazolási igény és számlázási feltétel. |
| Teljesítés | Az adott időszakban elvégzett munka, mennyiség és szükség esetén igazolás. Ez alapozza meg a számlázási ajánlást. |
| Számlatétel | A ténylegesen kiszámlázott megnevezés, mennyiség, egységár, áfa és összeg. A szolgáltatáshoz rendelés opcionális. A korábbi adatokat későbbi díj- vagy szerződésmódosítás nem írhatja át. |

A jelenlegi rendszerben a `BillingServiceItem` tárolja az eseti és rendszeres szolgáltatásokat. A rendszeres tétel saját céghez és partnerhez kapcsolható. A `ServiceRate` és a `ServicePeriod` előzményeit az egyesítéskor meg kell őrizni. A meglévő szolgáltatásokat ellenőrzött megfeleltetéssel kapcsoljuk majd a szerződéses szolgáltatásokhoz. Az eseti sablonok maradhatnak szerződés nélkül. A későbbi összetett FM-szerződésekhez célszerű lehetővé tenni több szolgáltatást egy szerződésen belül.

## Ideiglenesen eltérő számlakibocsátó

Előfordul, hogy év végén, az AAM-keret kimerüléséhez közeledve, a partnerrel egyeztetve átmenetileg másik saját cég állít ki számlát. Januárban ismét az eredeti cég számláz. Az alábbi példa ugyanazon társasház két külön szerződését szemlélteti.

| Szolgáltatás | Szerződő cég | Január–október | November–december | Következő január |
| --- | --- | --- | --- | --- |
| Takarítás | A Kft. | A Kft. | C Kft. | A Kft. |
| Portaszolgálat | B Kft. | B Kft. | B Kft. | B Kft. |

A hónaposzlopok a tényleges számlakibocsátót mutatják. C Kft. két számlájából önmagában nem következik új szerződés, az eredeti megszűnése vagy új rendszeres szolgáltatás. A portaszolgálatot a takarítás változása nem érinti.

**Javasolt időszakos hozzárendelés** (`ServiceBillingAssignment`). Rögzítendő a szerződéses szolgáltatás, a számlázó saját cég, az érvényesség kezdete és vége, a megállapodás és a partneri hozzájárulás hivatkozása, a megjegyzés és a jóváhagyás. A tényleges teljesítő és a számlakibocsátó szerepe külön ellenőrizhető legyen.

- Az AAM-keret figyelmeztetést adhat, de önmagában nem válthat számlázó céget. A program kérjen dokumentált döntést az eltérésről és annak szerződéses, adózási hátteréről.
- Az adott szolgáltatásra és elszámolási időszakra csak egyértelmű hozzárendelés alapján készüljön ajánlás. Átfedés vagy bizonytalan időszak esetén a kezelő döntsön. Ugyanarra a teljesítésre ne készüljön párhuzamos ajánlás két cégnél.
- Az ideiglenes hozzárendelés lejárta után ismét az érvényes alapbeállítás legyen irányadó. A januárban kiállított decemberi számlánál az elszámolási időszakot is vizsgálni kell.
- Tartós szerződőfél-változásnál a dokumentált szerződésmódosítást vagy új szerződést külön kell nyilvántartani. Minden korábbi számla az eredeti kibocsátójánál marad.

## Szolgáltatások előkészítése a számlaimportból

A [kimenő számlák importja](kimeno-szamlak.md) önállóan is lezárható legyen. A szolgáltatások hozzárendelése később, a megőrzött eredeti tételekből is elvégezhető legyen.

1. **Számlaazonosítás.** A saját cég és a számlaszám együtt azonosítja a bizonylatot. Az előtag előszűrés. Az Agent-válaszban ellenőrizni kell a számlaszámot, a bizonylattípust és a kibocsátó adószámát. Más cég számláját annak saját importjában kell feldolgozni.
2. **Csoportosítás.** A saját cég, az azonosított partner és a tétel megnevezése alapján készüljenek javaslatok. A partner és szolgáltatás egyezése más cégnél lehetséges kapcsolatot jelez. A helyszín, időszak és szerződés alapján a kezelő erősítse meg az összetartozást. A névegyezés önmagában kevés az összevonáshoz.
3. **Javaslat.** Legyen látható az eredeti számlák és tételek listája, az előfordulások száma, az első és utolsó ismert időszak, az egység, a legutóbbi díj, az áfakulcs és a feltételezett gyakoriság. A havi végösszegből ne következtessünk automatikusan havi átalányra, mert például a porta napidíjas is lehet.
4. **Korrekciók.** A sztornót és helyesbítést az eredeti számlával együtt kell értékelni. A sztornózott tétel ne növelje az ismétlődések számát, a helyesbítő különbözet ne váljon új díjjá. Hiányzó eredeti bizonylat esetén jelezni kell a bizonytalanságot.
5. **Jóváhagyás.** A kezelő meglévő szolgáltatáshoz rendelhet, új szolgáltatást készíthet elő, elhalaszthatja a döntést vagy kihagyhat például anyagköltséget, eseti munkát. A kihagyott tétel a számlán megmarad. Új rendszeres számlázási ajánlás csak az aktuális díj, hatály, gyakoriság és teljesítési feltételek jóváhagyása után indulhat.

## Az integráció előtt eldöntendő

- Melyik modul kezeli a közös szerződés-, szolgáltatás- és ingatlanazonosítókat, és hogyan feleltetjük meg a meglévő rekordokat?
- Milyen dokumentumot, jóváhagyási jogosultságot és érvényességi szabályt követelünk meg eltérő számlakibocsátó esetén?
- Hogyan kezeljük a hónap közbeni változást, a tört időszakot és az eredeti számla nélkül érkező korrekciót?
- Milyen feltételekkel tekintünk egy korábban importált teljesítést már kiszámlázottnak, ha másik saját cég volt a kibocsátó?
