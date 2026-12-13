# Kimenő számlák – fejlesztési referencia

**Jóváhagyott funkcionális terv · 2026. november 30. · Windows-kliens, első verzió**

A modul a saját cégek szolgáltatásaiból számlatervezetet készít, a jóváhagyott tervezetből a Számla Agenten keresztül papíralapú HUF-számlát állít ki, és nyilvántartja a vevővel szembeni követelést. A már kiállított számlák importtal kerülhetnek ugyanebbe a nyilvántartásba. A vevőnek az iroda küldi el a számlát. A meglévő rendszer működésének leírása a [fejlesztési kézikönyvben](fejlesztesi-dokumentacio.md) található. Az itt szereplő képernyők és adatcsoportok fejlesztési követelmények.

A [szolgáltatások és szerződések kapcsolata](szolgaltatasok-es-szerzodesek.md) című tervezési jegyzet rögzíti a TFM-Manager integrációjának irányát és a szolgáltatások felismerésének szabályait.

## 1. Adatmodell és felelősségek

| Adatcsoport | Tárolandó adatok és kapcsolatok |
| --- | --- |
| Saját cég számlázási beállításai | A meglévő saját céghez kapcsolódik az időben érvényes áfastátusz (áfás vagy AAM) és a kibocsátó Számla Agent-beállítása. A céget az adószáma azonosítja. Az Agent-kulcs Windows Hitelesítőadat-kezelőbe kerül, saját céghez rendelve. Beállításkor ismert számlával ellenőrizhető a tényleges kibocsátó. |
| Vevő | A közös partnertörzs rekordja. A számlán a kiállításkori vevőadatok (név, cím, szükség szerint adószám) is megmaradnak. Importkor a bizonytalan partneregyezést a kezelő tisztázza. |
| Szolgáltatástörzs | Az eseti sablon egyetlen kötelező adata a számlán is megjelenő név. Opcionális a bruttó díj, az egység és az áfakód. A rendszeres szolgáltatáshoz belső és számlázási név, vevő, alapértelmezett saját cég, díjszámítási mód, egység és alapértelmezett áfakód tartozik. Kapcsolódó adatok az időben érvényes bruttó egységdíjak és az aktív szolgáltatási időszakok. Később a szolgáltatás azonosítójához szerződés kapcsolható. |
| Tervezet és tételsorai | Kibocsátó, vevő, számladátumok, elszámolási időszak, fizetési mód és tételsorok. A törzsből választott sor őrzi a forrásszolgáltatást és az elszámolt időszakot. A kézi sorhoz elegendő a megnevezés, mennyiség, egység, díj és áfakezelés. |
| Kiállított számla | Kibocsátó, számlaszám, bizonylattípus, kapcsolódó eredeti számla, dátumok, felek, tételsorok és nettó/áfa/bruttó összegek a bizonylat szerint. Egyedi adatbáziskulcs a saját cég és a számlaszám együtt. A kiállított bizonylat adatai a törzs későbbi változtatásaitól függetlenek. |
| Követelés, rendezés és csatolmány | A számlához tartozik a pénzügyi állapot, a dátummal és összeggel rögzített rendezés, a beszámított jóváírás hivatkozása, valamint a PDF relatív útvonala és mentési állapota. A számlázás, a PDF mentése és a pénzügyi rendezés állapota külön követhető. |

## 2. Szolgáltatások és ajánlott mennyiségek

Az eseti sablon minden vevőnél és saját cégnél használható. A mennyiséget számlázáskor kell megadni, az ajánlott értékek módosíthatók. Díjtörténet és aktív időszak csak a havi rendszerességű szolgáltatásnál van. Ennek elszámolása lehet havidíjas vagy napidíjas. Az „Átrium Társasház – általános épülettakarítás” például önálló, vevőhöz kötött szolgáltatás, 850 000 Ft bruttó havidíjjal. A díjváltozást kezdő hónappal kell rögzíteni. A tervezet a számlázott hónapra érvényes díjat ajánlja.

| Példa | Számítás | Megjelenés számlázáskor |
| --- | --- | --- |
| Épülettakarítás vagy fix havidíjas porta | Teljes hónapra egy havidíj. Tört hónapra havidíj × aktív naptári napok / hónap naptári napjai. | Havi ajánlás, megtekinthető számítással és felülírható értékkel. |
| Napidíjas porta | Bruttó napidíj × aktív naptári napok. Hétvége és ünnepnap is számít. | 40 000 Ft/nap díjjal a teljes november 30 nap, azaz 1 200 000 Ft. |
| Eseti járőrözés | Bruttó egységdíj × kézzel megadott személyóra. Két fő négyórás szolgálata 8 személyóra. | Eseti tételként választható. A mennyiséget a kezelő adja meg a tényleges munkából. |
| Garázstakarítás, extrém takarítás | Eseti szolgáltatás a megfelelő egységgel és díjjal. | A törzsből választható ki az adott számlára. |
| Zöldhulladékzsák, lámpatest | Szabad tételsor, kézi mennyiséggel, egységgel és díjjal. | Külön termék- és készlettörzs nélkül is számlázható. |

Egy szolgáltatáshoz több aktív időszak rögzíthető. A kezdő- és zárónap is elszámolható, a folyamatos időszak vége nyitott lehet. A havi számításhoz a tárgyhónapba eső aktív napokat egyszer kell számítani. Például november 1–10. és 21–30. között összesen 20 nap jár. Az arányosított összeg és a mennyiség a tervezetben módosítható. A szolgáltatási időszakok későbbi újraindulást is megengednek. Az eseti járőrözés ettől továbbra is kézzel indítható. Szerződéskezelés, munkaidő- és feladatnyilvántartás későbbi modulhoz tartozik.

## 3. Ajánlás, tervezet, dátumok és áfa

- A havi ajánlások a beállított naptól, alapból 25-étől jelennek meg a tárgyhónapra. Ha a beállított nap hiányzik a hónapból, annak utolsó napja számít. November 25-én tehát november 1–30. az ajánlott időszak. Csak az érintett hónapban aktív, ismétlődő szolgáltatások kerülnek a listára.
- Alapértelmezésben szolgáltatásonként külön számla készül. A kezelő összevonhat azonos kibocsátójú, vevőjű és összeillő számlafejadatokkal rendelkező ajánlásokat. Az egyes források és időszakok az összevonás után is követhetők. Második kliensen is látszódjon, ha az ajánlás már tervezetbe vagy kiállított számlára került.
- A fizetési határidő alapból a keltétől számított 8 naptári nap, szerkeszthető. Folyamatos teljesítésnél külön dátummező az időszak kezdete és vége, a kelte, a teljesítés és a fizetési határidő. A Folyamatos teljesítés jelölő alapból be van kapcsolva új rendszeres szolgáltatásnál. Ilyenkor a piszkozat teljesítési dátuma a fizetési határidőt követi. A szerkesztő figyelmeztet, ha az alábbi általános szabály eltérő dátumot eredményez.
- Az Áfa tv. 58. § szerinti általános időszakos esetben a teljesítés főszabály szerint az időszak utolsó napja. Ha a kelte és az esedékesség is megelőzi az időszak végét, a kelte számít. Az időszak végét követő esedékességnél a teljesítés az esedékesség napja, legfeljebb az időszak végét követő 60. nap. Példa: 2026. november 25-i kelte, novemberi időszak és 8 nap esetén a határidő és a javasolt teljesítés egyaránt december 3. Az Agent XML-ben a vevő főkönyvi adatainál a `folyamatosTelj`, `elszDatumTol`, `elszDatumIg` mezők hordozzák az időszak adatait. [NAV-tájékoztató](https://nav.gov.hu/pfile/file?path=/ado/afa/Tajekoztato_-_Idoszakos_elszamolasu_ugyletekre_vonatkozo_szabalyozas_valtozasa) · [Számla Agent XML és XSD](https://docs.szamlazz.hu/hu/agent/generating_invoice/xml)
- A szolgáltatás **bruttó egységdíja rögzített**. Áfás kibocsátónál a szolgáltatás alapértelmezett áfakódjával kell visszaszámolni a nettót és az áfát. AAM kibocsátónál a tétel AAM jelölést kap, a nettó megegyezik a bruttóval. Kibocsátóváltáskor minden sort és összesítőt újra kell számítani. Például 127 000 Ft bruttó díj 27%-os kulccsal 100 000 Ft nettó és 27 000 Ft áfa, AAM esetén 127 000 Ft nettó. A végleges összegeket a visszakapott számlával kell egyeztetni.

## 4. AAM-keret cégenként és évenként

A kiválasztott saját cégnél látszódjon az éves értékhatár, a felhasznált összeg, a fennmaradó keret és a tervezett számla utáni egyenleg. A teljes éves értékhatár 2026-ban 20 millió, 2027-ben 22 millió Ft. Az évhez tartozó értékhatárt a rendszer ismeri. Induláskor a felhasználást a cég számláinak importja alapozza meg. [NAV – éves értékhatárok](https://nav.gov.hu/ado/afa/Emelkedik_az_alanyi_adomentesseg_ertekhatara)

A monitor a beszámító ügyleteket a teljesítés éve szerint veszi figyelembe, függetlenül a pénzügyi rendezéstől. A tervezet csak előrejelzésben szerepel. Az eredeti, módosító és sztornóbizonylatok kapcsolata alapján a tényleges változás egyszer számítson. A történeti import teljességét cégenként ellenőrizni kell, mielőtt a kijelzett szabad keretre támaszkodunk. Évhatáron átnyúló korrekciók és speciális adózási esetek besorolását a bevezetés előtt könyvelővel kell ellenőrizni. A kibocsátót a kezelő választja a szolgáltatást ténylegesen teljesítő cégek közül. Kerettúllépést a rendszer már kiállítás előtt jelezzen.

## 5. Kiállítás, import és hibából folytatás

**Kiállítás.** Mentett tervezet → kezelői ellenőrzés → kiállítás a saját céghez tartozó Agent-beállítással → számlaszám és végleges adatok rögzítése → PDF mentése. A külső azonosítót a kérés elküldése előtt tartósan rögzíteni kell. Időtúllépés vagy alkalmazásleállás után ezzel kell lekérdezni a kiállítás eredményét az újabb beküldés előtt. Két kliens ugyanazt a tervezetet csak egyszer állíthatja ki. A papírszámla PDF-je a Windows-felhasználó által beállított NAS- vagy Synology Drive-gyökér alá, saját cég és év szerinti almappába kerül. Mentési hiba esetén a kiállított számlaszám megmarad, és a PDF mentése külön pótolható.

**Import.** A kezelő saját céget választ, majd megnyitja a számlaszámokat tartalmazó Excelt. A teljes Számlázz.hu-export is használható, egyetlen szükséges oszlopa a számlaszám. A TFM megőrzi az előtagot és a vezető nullákat, kiszűri az ismételt sorokat, majd számlaszám alapján lekéri az XML-adatokat és a számlaképet. Mentés előtt egyeznie kell a válasz számlaszámának és a kibocsátó adószámának a kért számlával és a kiválasztott céggel. A partner, a tételsorok, az összegek, a dátumok és a bizonylatkapcsolatok forrása a lekérdezett számla. [Számla XML lekérdezése](https://docs.szamlazz.hu/hu/agent/category/querying-xml) · [Agent-válaszok](https://docs.szamlazz.hu/hu/agent/querying_xml/response)

| Helyzet | Elvárt eredmény |
| --- | --- |
| Új számla | Egy bizonylat és egy kapcsolódó számlakép. Az importált pénzügyi állapot kézi egyeztetésre vár. |
| Ismételt import, teljes rekord | Kihagyás. A kézzel rögzített fizetések és beszámítások megmaradnak. |
| A számla megvan, a PDF hiányzik | Csak a hiányzó számlakép pótlása. |
| Ismeretlen sorszám, eltérő kibocsátó, sikertelen lekérés | A sorhoz olvasható hibajelzés tartozik. A többi feldolgozható, a hibás sor később újrapróbálható. |
| Sztornó vagy helyesbítés | Az önálló bizonylat és eredeti hivatkozás megőrzése. A fordított importsorrend és az ismételt import is ugyanarra az eredményre vezessen. |

**Pénzügyi rendezés.** A kezelő a TFM-ben rögzíti a rész- vagy teljes beérkezést, a visszafizetést és a jóváírás beszámítását. Dátum, összeg és fizetési mód alapján követhető a fennmaradó követelés. A beszámítás ugyanazon saját cég és vevő tételei között lehetséges, mindkét oldalon legfeljebb a rendelkezésre álló összegig, egy tranzakcióban. A jóváíró bizonylat behozatala és a jóváírás felhasználása két külön esemény. Importkor a korábbi kiegyenlítések hiánya „Egyeztetésre vár” állapotként látszódjon. A rendezéseket a TFM helyben kezeli, Agent felé küldés nélkül.

## 6. WPF-felületek és meglévő rendszerkapcsolatok

| Képernyő | Műveletek és megjelenítés |
| --- | --- |
| Saját cégek | Áfastátusz és érvényesség, céghez rendelt Agent-hitelesítés, beállítás ellenőrzése. |
| Tételek / szolgáltatások | Keresés vevőre és szolgáltatásra, cég és gyakoriság szerinti szűrés, díjtörténet, aktív időszakok és újraindítás. |
| Számlázási ajánlások | Hónap, vevő, szolgáltatás, ajánlott mennyiség és bruttó díj, tervezet vagy kiállítás állapota. Tervezet létrehozása külön vagy kijelölt sorokból. |
| Számlaszerkesztő | Kibocsátó, vevő, időszak, dátumok, törzs- és kézi sorok, nettó/áfa/bruttó összesítő, AAM-keret előnézete, mentés és kiállítás. |
| Kimenő számlák és részletek | Szűrés saját cég, vevő, dátum és állapot szerint. Számlakép megnyitása, kapcsolódó bizonylatok, követelés és rendezések. |
| Import | Saját cég, Excel kiválasztása, sorszámonkénti eredmény, új/kihagyott/pótolt/hibás darabszám és újrapróbálás. |

A vizuális alap a [látványtervgaléria](../Latvanytervek/index.html) és a [közös WPF-téma](../TFM-ACCOUNTING.Desktop/Themes/Accounting.xaml). A jóváhagyott szolgáltatásszerkesztő és számlaszerkesztő mintáját kövessük magyar feliratokkal, lekerekített mezőkkel, állapotjelvényekkel és művelethez illő ikonokkal.

A Data rétegben a saját cég, partner és a megfelelő adatbázisbeli törzslisták közösek. A kimenő bizonylatok, tervezetek és rendezések saját tárolást kapnak. A Business réteg követi a meglévő `Response<T>`, `RowVersion` és tranzakciós mintákat. Az [ObligationService](../TFM-ACCOUNTING.Business/Obligations/ObligationService.cs) és a [rendezési műveletek](../TFM-ACCOUNTING.Business/Obligations/SettlementOperations.cs) a bejövő oldalhoz kötődnek. A kimenő befizetéseket külön üzleti szolgáltatás kezeli, így a jelenlegi Pénzmozgások nézet tartalma és előjelkezelése megmarad. A közös [csatolmánymappa-beállítás](../TFM-ACCOUNTING.Business/Attachments/AttachmentFolderSettings.cs) újrahasználható. A Desktop a Business műveleteit hívja.

## 7. Fejlesztési sorrend és átvétel

| Szakasz | Helyi elfogadási próba |
| --- | --- |
| 1. Saját cégek és szolgáltatástörzs | Meglévő cég kiegészíthető, vevőhöz saját díj rendelhető. Díjváltás, szünet és újraindítás után a korábbi hónap visszaszámolható. Párhuzamos szerkesztésnél a második mentés ütközést jelez. |
| 2. Ajánlások és tervezetek | November 25-én a novemberi ajánlás látszik. Február 28/29 napja, tört hónap, napidíj, kézi személyóra, szabad terméksor, összevonás és kibocsátóváltás az elvárt eredményt adja. |
| 3. Számla Agent és PDF | Tesztfiókban ellenőrizendő a kibocsátó, az időszak XML-mezői és megjelenése a számlaképen, a kerekítés és a papírszámla. Kapcsolatszakadás, dupla kattintás és átmeneti mappahiba után egy kiállított számla marad. |
| 4. Import és keretfigyelés | Ugyanazt az Excelt kétszer, majd két kliensen betöltve azonos darabszám és keret adódik. Normál, helyesbítő és sztornóbizonylat, hibás cég, hiányzó PDF és évváltás külön kipróbálandó. |
| 5. Rendezések és regresszió | Részfizetés, teljes fizetés, visszafizetés és beszámítás után helyes a hátralék. Két egyidejű beszámítás együtt sem lépheti túl a jóváírást. Azonos bejövő tesztadatokkal a korábbi Tétellista és Pénzmozgások kimutatása változatlan eredményt ad. |

A migrációk és integrációs próbák célja helyi SQL Server LocalDB. Az Agent-műveletekhez tesztfiókot, a fájlpróbákhoz elkülönített csatolmánymappát használunk. Éles Azure SQL-migrációról és átállásról külön döntés szükséges. Az Android-kliens későbbi fejlesztési körbe tartozik.

### A saját cég beállítása a Windows-kliensben

A **Saját cégek** képernyőn válassz ki egy mentett céget, majd nyisd meg a **Számlázási beállítások** ablakot. Az áfastátusz és a kulcs külön menthető. A meglévő cégek üres előzménnyel indulnak. A kezdőnap előtt a státusz ismeretlen. Új kezdőnappal új időszakot rögzíthetsz, azonos kezdőnappal megerősítés után javíthatod a besorolást. A törlés a kijelölt változást vonja vissza.

A Számla Agent ellenőrzéséhez a cég teljes magyar adószáma, Agent-kulcsa és egy ismert számlaszáma szükséges. Fejlesztéskor a tesztfiók adatait használd. A sikeres lekérdezés után a Windows Hitelesítőadat-kezelő a formázás nélküli adószámhoz rendeli a kulcsot az aktuális felhasználó gépén. A többi munkaállomáson a kulcsot külön kell megadni. A sémaváltozás neve `CompanyVatHistory`, az új tábla `CompanyVatPeriods`.

### Szolgáltatások kezelése

A helyi adatbázishoz a `ServiceCatalog` migráció szükséges. Az új szolgáltatás alapból eseti. A jelleg az első mentés után rögzül. Rendszeres szolgáltatásnál a Díjtörténet fülön év.hó formában add meg a díj kezdőhónapját, majd add hozzá a díjat. Az Aktív időszakok fülön a kezdőnap kötelező, a végdátum nyitva maradhat. Azonos kezdettel a meglévő sor javítható. Szüneteltetéskor zárd le a nyitott időszakot, újrainduláskor adj hozzá új időszakot. A Mentés gomb az összes fül módosítását együtt rögzíti. Az Aktív kapcsoló a teljes törzsbejegyzés használhatóságát szabályozza.

### Piszkozatok készítése havi ajánlásokból

A helyi adatbázishoz az `OutgoingDrafts` migráció tartozik. A Kimenő számlák képernyőn a Számlázásra vár fülön jelöld ki az esedékes ajánlásokat. A fejléc jelölőnégyzete a látható listát választja ki. A várható sorok előnézetként használhatók. Az összevonáshoz a vevőnek, a saját cégnek, a hónapnak, az időszakos elszámolás beállításának és a határidő napjainak egyezniük kell.

A tervezet kelte a készítés napja, a kezdő fizetési mód átutalás. Az időszak alapértéke a kiválasztott hónap. A sorok őrzik az aktív dátumtartományokat. Tört havidíjnál az arányosított bruttó díj egy egységként kerül a piszkozatba. Napidíjnál a mennyiség az aktív napok száma. A teljesítés napjára érvényes céges áfastátusz szükséges. A nettó értéket soronként két tizedesre kerekítjük.

A Piszkozatok fülön dupla kattintással vagy a Szerkesztés gombbal nyitható meg a mentett tervezet. A hónapszűrő mindig az eredeti ajánlás hónapjára vonatkozik. A vevő és a forrásszolgáltatások kötöttek. A kiállító, az időszak, a fizetés adatai, a megjegyzés és a soradatok szerkeszthetők. A forráshónap és a szolgáltatás együttes egyedisége védi az ajánlásokat az ismételt felhasználástól. A teljes piszkozat törlésével minden kapcsolódó ajánlás felszabadul.

### Megjegyzések és teljesítési időszak

A szolgáltatás és a piszkozat meglévő `Continuous` mezőjének felirata Folyamatos teljesítés. Az új `DraftLineNotes` migráció a tételenkénti, legfeljebb 2000 karakteres megjegyzést tárolja. A számla és a tételek megjegyzése egymástól független.

Folyamatos teljesítéskor a piszkozat megjegyzése az elszámolási időszakot követi, például „Számviteli teljesítés 2026 december”. Több hónapnál a kezdő és a záró hónap is szerepel. A program az automatikus első sort frissíti, a külön sorban hozzáírt szöveget megőrzi. A kézzel átírt megjegyzés elsőbbséget élvez. Az időszak kezdete és vége a dátumválasztókkal módosítható. Az időszak szerkesztése a fejadatot módosítja, az ajánlás eredeti hónapját, a mennyiséget és a díjat a program megtartja.
A Saját cégek számlázási beállításaiban a számlaelőtag, a bank neve és a bankszámlaszám külön menthető. A mezők cégenként az adatbázisban tárolódnak, RowVersion-védelemmel. A CompanyInvoiceSettings migráció szükséges. A meglévő cégek üres mezőkkel indulnak. Az előtagot előzetesen a Számlázz.hu felületén kell létrehozni.

### PDF-fájlnevek

A PDF neve a számlán szereplő partnernévből, a számla sorszámából és a teljesítési dátum magyar év–hónap értékéből áll. A forma `Partner neve - Számla sorszáma - év hónap.pdf`, például `Átrium - P-2026-1 - 2026 november.pdf`.

A fájlnév hónapját a végleges számla teljesítési dátuma határozza meg. Novemberi elszámolási időszak és december 3-i teljesítés esetén a fájlnév vége `2026 december.pdf`. Az ékezeteket megőrizzük, a Windows-fájlnevekben tiltott karaktereket biztonságos karakterre cseréljük. A relatív útvonalat mentéskor eltároljuk, így későbbi partnernév-változás után is megtalálható a dokumentum. A PDF-pótlás a már eltárolt útvonalat használja.

### Számla Agent-kiállítás

Az InvoiceIssuing migráció a piszkozatnál tárolja a tartós külső azonosítót, a kulcs nélküli beküldési XML-t, a végleges számlaszámot, a lekérdezett XML-t és a PDF relatív útvonalát. A beküldés kezdetétől a tervezet zárolt, a szolgáltatás–hónap foglalás megmarad.

A Piszkozatok fülön a kijelölt sor Kiállítás / Eredmény ellenőrzése művelete indítja a beküldést. A kezelő megerősíti a kibocsátót, a vevőt és a végösszeget. A kelte a mai nap legyen. A partner teljes címét, a céges áfastátuszt és banki adatokat a program ellenőrzi. A beküldés a piszkozat mentett teljesítési dátumát használja.

Megszakadás után a program ugyanazon külső azonosítóval kizárólag lekérdezi az eredményt. Kifejezett Agent-elutasítás után a tervezet újra szerkeszthető. Ha a lekérdezés nem igazolja a kiállítást, a zárolás megmarad, és az eredményt a Számlázz.hu felületén is ellenőrizni kell. Az automatikus újrabeküldés későbbi döntést igényel.

A Számlák fülön a kiállított bizonylat számlaszáma látható. Ugyanaz a művelet pótolja a PDF-et is. A mappa cégazonosító és teljesítési év szerint képződik, a fájlnév a vevő nevét, a számlaszámot és a teljesítési hónapot tartalmazza. A program papírszámlát kér, az e-mail-küldés kikapcsolt. A kulcsot az aktuális Windows-profilból olvassa. A funkciót elsőként a tesztfiókhoz beállított saját céggel kell kipróbálni.

### Szabad számlakészítés és új tételsorok

A FreeInvoiceLines migráció után az Új számla gomb ajánlás nélkül is létrehoz piszkozatot. A vevő az első mentéskor választható. A saját cég, fizetési mód, dátumok és megjegyzések ugyanabban a szerkesztőben kezelhetők.

A szerkesztő aktív eseti szolgáltatásokból ajánl nevet, egységet, bruttó díjat és alapáfát. A hiányzó adatok kitöltendők. Az Egyedi tétel művelettel termék, eszköz vagy egyéb szabad megnevezés adható hozzá. A sorok módosíthatók és eltávolíthatók, legalább egy tétel szükséges a mentéshez. A kézi és az eseti sablonból másolt sor szolgáltatásfoglalás nélkül tárolódik. A havi ajánlásból származó sor megőrzi a forrásszolgáltatást és a forráshónapot. Eltávolítása felszabadítja az adott ajánlást.

Az áfastátusz és a kiállítás ugyanazokat a szabályokat használja az ajánlásból és a szabadon létrehozott piszkozatnál.

A piszkozatszerkesztő felső sora Saját cég, Vevő, Fizetési mód sorrendű. A második sorban az öt dátummező és a Folyamatos teljesítés jelölő található. A harmadik sorban az eseti szolgáltatásválasztó, a Hozzáadás és az Egyedi tétel műveletek szerepelnek.
### Sztornózás – 20261210193500_InvoiceReversal

A Számlák sorvégi menüjében indítható. Az indok az Agent megjegyzése. A külső azonosítós előellenőrzés után RowVersion védi a Pending/PendingRelease foglalást. Bizonytalan válasznál nincs ismételt küldés, kézi egyeztetés szükséges. Siker esetén az eredeti Done állapotú, a külön sztornóbizonylat OriginalNumber mezője azonos cégen belül hivatkozik rá. A tételösszegek pozitív nagyságok, a sztornó előjele a dokumentum szintjén negatív. Ezt a későbbi kimutatásokban is figyelembe kell venni. Visszahelyezéskor az eredeti sorok ServiceId mezője kiürül. Az ST- azonosító helyi, a sztornó PDF forrása a mentett Agent válasz.

### Számla másolása

A normál és sztornózott eredeti számlák másolata új, mentésig átmeneti piszkozat. A kelte a mai nap, a határidő nyolc nappal későbbi. A másolat kézi tételeket tartalmaz, az eredeti foglalásokat nem módosítja. A mennyiséget időszakváltáskor is ellenőrizni kell. Sztornózáskor a gyors másolás és az ajánlások felszabadítása kizárják egymást. A másolat elvetése a sikeres sztornót nem érinti.

### Helyesbítés – 20261210210000_InvoiceCorrection

Az eredeti normál vagy helyesbített számla menüjéből indítható. A CorrectionOf az eredeti számlaszámot jelöli cégen belül, a PreviousInvoiceId az előző állapotot tároló bizonylatot. Egy előzménynek legfeljebb egy közvetlen folytatása lehet. A ReversalState értéke mentett piszkozatnál Correcting, kiállítás után Corrected. A be nem küldött piszkozat törlése visszaállítja a korábbi állapotot.

A tételsorok az új végállapotot tárolják. A kimutatásokban a helyesbítés előjeles CorrectionGross mezője számít. Az Agent XML csak az eltérést tartalmazza. Azonos egységárnál a mennyiségi különbözetet küldjük, kerekítési eltérésnél vagy tételcserénél negatív és pozitív sort. A teljesítés és az időszak az eredeti marad. A fizetési határidő alapból a helyesbítés keltétől nyolc nap. Pusztán fejlécmegjegyzés változása nem elegendő. A helyesbítés nem foglal új ajánlást.

### Számlaimport véglegesítése – 20261213140615_InvoiceImport

A kliens új verziójához az InvoiceImport migráció szükséges. A migráció az InvoiceDrafts és a DraftLines táblát bővíti. Az előjeles importtételeket az ImportDecision különíti el. A kézi piszkozatok pozitív mennyiségre, árra és összegre vonatkozó szabálya megmarad. A visszafelé migrálás elveszítené az importadatokat, és előjeles sorok esetén a régi megszorítás visszaállítása meghiúsulhat.

Az „Import véglegesítése” jóváhagyás után az ellenőrzött, azonosított vagy létrehozható vevőjű HUF-számlákat menti. Az új, teljes magyar adószámú partner alapértelmezett típusa Vállalkozás. Azonos név és eltérő adószám esetén kézi egyeztetés szükséges. A lista a teljesítés hónapjában mutatja a számlát. Ez a dátum önmagában nem igazol szerződéses elszámolási időszakot.

- A számlaszámot, a kibocsátó adószámát és az előnézet adatait a PDF-es válasszal ismét ellenőrizni kell. Az XML a PDF nélkül marad meg.
- A partner és a számla mentése közös tranzakció. A PDF írása ezután történik. Új útvonal csak sikeres fájlmentés után kerül a számlához. Ismételt importkor a meglévő számlát a rendszer kihagyja, a hiányzó PDF-et pótolja. Eltérő tartalmú fájlt nem ír felül.
- A szolgáltatási döntés tételenként tárolódik. A Link történeti kapcsolatot ment, a Create jóváhagyásra váró nevet, a Skip kihagyást, a Later halasztást, az Excluded kizárt tételt jelöl. A történeti hozzárendelés nem foglal automatikusan hónapot. A szolgáltatástörzsben nem jön létre automatikusan aktív szerződés.
- Az import nem rögzít kiegyenlítést. A számlalistában a bizonylat típusa mellett az „Import” jelölés látható, például „Normál · Import”. A pénzügyi állapot megjelenítése a későbbi követeléskezelési modul feladata.

### Szolgáltatások importja a mentett tételekből

A Szolgáltatások menü „Szolgáltatások importja” gombja a véglegesített importok Create és Later döntésű, pozitív mennyiségű és összegű normál tételeit mutatja. A sztornózott és helyesbített eredetik kimaradnak. Nem kell újra megnyitni az Excelt vagy lekérni a számlákat. A lekérdezés valamennyi hónapot figyelembe veszi.

A csoport kulcsa a kibocsátó, a partner, a tételnév, a mennyiségi egység, a döntés és a javasolt név. A megjelenő egységdíj a legutóbbi keltezésű tétel bruttó összege osztva a mennyiséggel. A kezelő ellenőrizheti a forrástételeket, majd a következők közül választhat.

- Meglévő szolgáltatáshoz rendelés. A rendszeres szolgáltatásnak ugyanahhoz a partnerhez kell tartoznia. Eltérő saját cégnél külön megerősítés szükséges.
- Új eseti sablon. A sablon nincs a számla partneréhez vagy kibocsátójához kötve.
- Új rendszeres szolgáltatás. A szerkesztő átveszi a partnert és a kibocsátót. A díj hatályát, az elszámolás módját és az aktív időszakot jóvá kell hagyni. AAM esetén meg kell adni az alapértelmezett szolgáltatási áfakódot.
- Kihagyás. A számlatétel megmarad, a csoport kikerül a feldolgozandók közül.

A szolgáltatás és a történeti kapcsolatok mentése közös tranzakció. Mentésig a javaslat újra megnyitható. A kapcsolat nem foglal le számlázási hónapot, ezért az aktív időszak kezdete előtt ellenőrizni kell a már kiszámlázott időszakokat.
