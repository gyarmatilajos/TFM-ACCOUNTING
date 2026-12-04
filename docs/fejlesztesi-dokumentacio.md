# TFM Accounting fejlesztési kézikönyv

Állapotfelvétel 2026. november 15. A dokumentum a Windows-kliens jelenlegi működését, a jóváhagyott felületi döntéseket és az Android-kliens eddig egyeztetett irányát rögzíti.

## 1. Hatókör és technológia

A rendszer belső nyilvántartás bejövő számlákhoz, egyéb költségekhez, nettó bérhez és járulékhoz/adóhoz. Több saját cég adatait kezeli közös partner- és törzsadatlistákkal. Több kliens dolgozhat ugyanazon az adatbázison. Minden összeg HUF, az adatmodell legfeljebb két tizedesjegyet enged. A Windows-kliensben nincs alkalmazáson belüli felhasználókezelés. Kimenő számlák, folyószámla és alkalmazásbeli jogosultságkezelés bővítési irányok.

| Projekt | Technológia | Felelősség |
|---|---|---|
| `TFM-ACCOUNTING.Data` | C#, .NET 10, EF Core 10.0.11, SQL Server/Azure SQL | Entitások, kapcsolatok, indexek, migrációk, DbContext és kapcsolatgyár |
| `TFM-ACCOUNTING.Business` | C#, .NET 10 | Üzleti szabályok, lekérdezések, DTO-k, validáció, `Response<T>`, fájlműveletek |
| `TFM-ACCOUNTING.Desktop` | .NET 10 Windows, WPF/XAML | Navigáció, képernyők, párbeszédablakok és telepített kliens konfigurációja. A törzsadatoldalak ViewModelt, több tételablak XAML code-behindot vagy C#-ban épített nézetet használ |

A solution a [TFM-ACCOUNTING.slnx](../TFM-ACCOUNTING.slnx). A függőségi irány **Desktop → Business → Data**. A kliens az [ApplicationServices](../TFM-ACCOUNTING.Business/ApplicationServices.cs) osztályból kapja a szolgáltatásokat. Az [AccountingDatabase](../TFM-ACCOUNTING.Data/AccountingDatabase.cs) LocalDB-nél a SQL Server, Azure SQL-nél az Azure SQL szolgáltatót konfigurálja. A szolgáltatások műveletenként rövid életű DbContextet kérnek a gyártól.

## 2. Adatbázis

A korábban egyeztetett hét alapentitást öt adatbázisbeli típustábla egészíti ki. Az alábbi mezőkben a zárójeles szám a szöveg maximális hosszát jelöli.

| Tábla | Mezők és kapcsolatok |
|---|---|
| `OwnCompanies` | `Name` (200), `ShortName` (50), `TaxNumber` (20), `PostalCode` (10), `City` (100), `AddressLine` (200), `Notes` (2000), `IsActive` |
| `Partners` | Saját cégnél felsorolt törzsmezők, kötelező `PartnerTypeId`, opcionális `BankAccountNumber` (50) |
| `Obligations` | Kötelező `OwnCompanyId`, `PartnerId`, `ObligationTypeId`, `DueDate`, `Amount`. Opcionális `CategoryId`, `Description` (200), `PeriodYear` és `PeriodMonth`, `PaymentMethodId`, `OriginalObligationId`, `Notes` (2000). `IsArchived` jelzi az archiválást |
| `InvoiceDetails` | `ObligationId` közös elsődleges kulcs, `OwnCompanyId` és `PartnerId` technikai kulcsmezők, `InvoiceNumber` (100), `InvoiceTypeId`, `IssueDate`, `PerformanceDate`, `NetAmount`, `VatAmount`. Bruttó összeg az `Obligations.Amount` mezőben |
| `CostCategories` | `Name` (100), `Notes` (2000), `IsActive`. Közös, egyszintű kategórialista, csoporton belül egyedi névvel |
| `PaymentEntries` | `ObligationId`, `SettlementTypeId`, `SettlementDate`, előjeles `Amount`, opcionális `PaymentMethodId`, `Reference` (200), `SettlementGroupId` és `Notes` (2000) |
| `Attachments` | `ObligationId`, `OriginalFileName` (255), egyedi Unicode `RelativePath` (850), `ContentType` (100), `FileSizeBytes`, `Notes` (2000) |
| `PartnerTypes` | Közös típustörzsmezők. Kezdőértékek: Vállalkozás, Magánszemély, Hatóság |
| `ObligationTypes` | Típustörzsmezők, `HasInvoiceDetails`, `RequiresPeriod`. Kezdőértékek: Bejövő számla, Egyéb költség, Nettó bér, Járulék / adó |
| `InvoiceTypes` | Típustörzsmezők, `RequiresOriginalInvoice`. Kezdőértékek: Normál, Módosító, Érvénytelenítő |
| `PaymentMethods` | Típustörzsmezők. Kezdőértékek: Átutalás, Készpénz, Bankkártya, Csoportos beszedés, Egyéb |
| `SettlementTypes` | Típustörzsmezők, `IsCreditOffset`. Kezdőértékek: Pénzmozgás, Jóváírás beszámítása |

A típustörzsek közös mezői az egyedi belső `Code` (50), az egyedi `Name` (100), `Notes` (2000) és `IsActive`. A közös technikai mezők az `Id`, `CreatedAtUtc`, `UpdatedAtUtc` és `RowVersion`. A számlaadatok közös kulcsot és külön `RowVersion` mezőt használnak, UTC-időbélyegek nélkül. A dátumok SQL `date`, a pénzügyi összegek `decimal(18,2)` típusúak.

- Egy tételhez legfeljebb egy számlaadat-rekord, több rendezés és több csatolmány tartozik. Az eredeti számla hivatkozása az `Obligations` táblára mutat.
- A számlaszám saját cég + partner + számlaszám szerint egyedi. Az összetett idegen kulcs biztosítja, hogy a számlaadatok cég- és partnerkulcsa megegyezzen a tételével.
- Az adószám vagy belső azonosító a saját cégek és a partnerek táblájában külön-külön egyedi. A kapcsolatok törlése korlátozott. A törzsadatok életciklusát inaktiválással kezeljük.
- Kiemelt indexek a cég/határidő, időszak/típus, számladátumok, rendezés dátuma és a beszámítási csoport/tétel egyediségére. Emellett a konfigurációk és az EF migrációk rögzítik a további idegen kulcsindexeket és ellenőrző feltételeket.

A séma elsődleges forrása az [AccountingDbContext](../TFM-ACCOUNTING.Data/AccountingDbContext.cs), az [entitáskonfiguráció](../TFM-ACCOUNTING.Data/Configurations/EntityConfigurations.cs), a [törzsadat-konfiguráció](../TFM-ACCOUNTING.Data/Configurations/LookupConfigurations.cs) és az [EF-migrációk](../TFM-ACCOUNTING.Data/Migrations/). A migrációk a kezdeti sémát, az opcionális leírást, a számlaidőszakok feltöltését, a Unicode csatolmányútvonalat és a partner bankszámlaszámát tartalmazzák.

## 3. Üzleti szabályok

### Saját cégek, partnerek és beállítások

- A teljes név és az adószám vagy belső azonosító kötelező. A rövid név, a címadatok, a megjegyzés és a partner bankszámlaszáma opcionális. Az üres opcionális szöveget a szolgáltatás nullként menti.
- Ismeretlen adószám esetére a saját cég és a partner űrlapja `BELSO-…` azonosítót generálhat. Azonos partnernévnél a rendszer adószámmal vagy belső azonosítóval listázza az egyezéseket. A felhasználó megnyithatja a meglévő rekordot, megerősítheti a külön partner mentését, vagy visszatérhet az űrlapra.
- A **Beállítások** hat csoportja a költségkategória és az öt típustörzs. Az üzleti működést a típusjelzők adják. A név, a megjegyzés és az aktív állapot módosítható. A működés kiválasztása létrehozáskor történik. Új hivatkozásokhoz aktív elemeket kínál a kliens, egy meglévő inaktív hivatkozás megőrizhető.

### Tételek és számlák

- A leírás opcionális, legfeljebb 200 karakter. Cég, partner, típus, határidő és nem nulla összeg szükséges. Az adott tételtípus jelzője dönti el, hogy szükséges-e a számlaadat vagy a havi időszak.
- Számlánál az időszakot mentéskor a teljesítés dátuma adja. A nem számla tételeknél az év és a hónap külön választható, új tételnél az aktuális hónap és év az alapértelmezés. A két érték együtt adható meg. Bér és járulék esetén az időszak kötelező.
- A nettó és az áfa összege egyezzen a bruttóval. A módosító és érvénytelenítő típushoz azonos saját céghez és partnerhez tartozó eredeti számla kell. A Business ellenőrzi az önhivatkozást és a körkörös láncot.
- Rendezéssel rendelkező tételnél a cég, a partner, a típus és az összeg előjele rögzített. Az új összeg abszolút értéke legalább a már rendezett összeg. Ha egy másik számla hivatkozik a tételre, a cég, partner és számlajelleg szintén védett.
- Archiválás és visszaállítás külön művelet. Az alaplista az aktív tételeket mutatja. A főképernyő összesítői a beállított szűrő hatókörében számolnak, ezért az archiválási szűrő a kimutatott értékeket is érinti.

### Rendezések és pénzmozgások

- Hátralék = a tétel összege mínusz a hozzá tartozó rendezések előjeles összege. Az állapot **Nyitott**, ha a rendezett összeg nulla, **Rendezett**, ha a hátralék nulla, egyébként **Részben rendezett**. Lejárt egy pozitív hátralékú tétel a határidő után.
- Pénzmozgásnál a fizetési mód kötelező. A szolgáltatás kezeli a pozitív kötelezettség kifizetését, a negatív egyenleg visszafizetését, a részrendezést és a teljes hátralék rendezését. A hátralékot mentéskor újra ellenőrzi.
- Jóváírás beszámításakor azonos cég és partner két ellentétes előjelű egyenlege kapcsolódik. Két ellentétes összegű `PaymentEntry` keletkezik egy csoportazonosítóval. A módosítás és a visszavonás mindkét oldalt érinti. A jóváíró vagy módosító számla így rendezhető az eredeti számla hátralékával szemben.
- A **Tényleges pénzmozgások** kimutatás a rendezés dátumára szűr, és a kifizetést, illetve a visszakapott összeget külön mutatja. A beszámítás ebben a kimutatásban nem szerepel.

### Párhuzamos munka és hibakezelés

Szerkesztéshez az eredetileg betöltött `RowVersion` kell. Verzióütközésnél frissíteni kell az adatokat. A tétel- és rendezésírások `Serializable` tranzakcióban futnak. Így a hátralék, a számlahivatkozások és a kétoldalú beszámítás ellenőrzése a művelet része. Bizonytalan tranzakciós eredménynél újraolvasás szükséges a művelet megismétlése előtt.

A [Response.cs](../TFM-ACCOUNTING.Business/Common/Response.cs) eredménytípusa a `Success`, `Failure`, `Invalid` és `ConfirmationRequired` gyártómetódusokat használja. A hívók a sikerjelzőből, hibakódból, üzenetből, mezőhibákból és figyelmeztetésekből dolgoznak. Eredmény nélküli műveletnél `Response<Unit>` használható. A normál validáció és a verzióütközés felhasználóbarát hibát ad. Olyan metódusnál, amely átvesz `CancellationToken`-t, a kért megszakítás továbbterjedhet.

## 4. Business metóduskatalógus

| Szolgáltatás | Nyilvános műveletek |
|---|---|
| [OwnCompanyService](../TFM-ACCOUNTING.Business/OwnCompanies/OwnCompanyService.cs) | `ListAsync` lapozott keresés, `GetAsync` adatlap, `SaveAsync` létrehozás/szerkesztés, `SetActiveAsync` állapotváltás |
| [PartnerService](../TFM-ACCOUNTING.Business/Partners/PartnerService.cs) | `ListAsync`, `GetAsync`, `SaveAsync`, `SetActiveAsync`, `ListTypesAsync` partnertípus-választó |
| [SettingsService](../TFM-ACCOUNTING.Business/Settings/SettingsService.cs) | `ListAsync`, `SaveAsync`, `SetActiveAsync`. A [SettingsServiceFactory](../TFM-ACCOUNTING.Business/Settings/SettingsServiceFactory.cs) `Create` metódusa a csoport kulcsa alapján választ szolgáltatást |
| [ObligationService](../TFM-ACCOUNTING.Business/Obligations/ObligationService.cs) | `OptionsAsync` törzsadatok, `OriginalsAsync` választható eredeti számlák, `GetAsync` adatlap és összesítések, `ListAsync` lapozott lista és mutatók, `ExportRowsAsync` a teljes szűrt lista, `SaveAsync` rögzítés/szerkesztés, `SetArchivedAsync` archiválás/visszaállítás |
| [SettlementOperations](../TFM-ACCOUNTING.Business/Obligations/SettlementOperations.cs) | Az `ObligationService` része. `GetSettlementsAsync` rendezéslista és jelöltek, `SaveSettlementAsync` rögzítés/módosítás, `DeleteSettlementAsync` visszavonás, `CashMovementsAsync` dátumtartományos pénzmozgás-kimutatás |
| [AttachmentService](../TFM-ACCOUNTING.Business/Attachments/AttachmentService.cs) | `ListAsync`, `UploadAsync`, `OpenPathAsync`, `SaveCopyAsync`, `UpdateNotesAsync`, `RemoveAsync` |
| [AttachmentFolderSettings](../TFM-ACCOUNTING.Business/Attachments/AttachmentFolderSettings.cs) | `Read`, `Validate`, `Save` |

A DTO-k és paraméterek a szolgáltatások melletti `*Contracts.cs` fájlokban találhatók. Mentés új rekordnál üres azonosítóval, szerkesztésnél azonosítóval és a szükséges verziómezőkkel történik. A rendezés kontraktusa kétoldalú beszámításnál a másik oldal verzióját is hordozza.

### Lekérdezések

- **Tételek:** szöveges keresés számlaszámra vagy leírásra. Külön szűrő a saját cég, partner, típus, kategória, állapot, lejárat, csatolmány megléte, archív állapot, összegtartomány és dátumtartomány. Dátumként határidő, kiállítás, teljesítés vagy vonatkozási időszak választható. A gyors típusfülek a törzsadatkódot vagy a számlajelleget használják. Rendezés határidő, majd azonosító szerint, 25 tétel oldalanként. Az összesítők a teljes szűrt halmazból készülnek. A CSV export is ezt a halmazt használja, pontosvessző-elválasztással.
- **Saját cégek és partnerek:** név, rövid név és adószám/azonosító szerinti keresés, aktív állapot, rendezési irány és 25-ös felületi lapozás. A Partnerek nézetben külön típusszűrő van.

## 5. Windows csatolmánykezelés

A **Beállítások → Csatolmányok mappája** alatt Windows-felhasználónként megadható a NAS hálózati útvonala vagy a Synology Drive helyi szinkronmappája. A kliens teljes útvonalat vár, és ellenőrzi a mappa hozzáférhetőségét. Az érték a `%LOCALAPPDATA%\TFM Accounting\attachment-folder.txt` fájlba kerül. A megosztást a Windows, a külső szinkront a Synology Drive kliens kezeli. A TFM Accounting az elérhető mappában dolgozik.

- Támogatott kiterjesztések: PDF, JPG, JPEG, PNG, DOC, DOCX, XLS, XLSX, CSV. A [típuslista](../TFM-ACCOUNTING.Business/Attachments/AttachmentFileTypes.cs) adja az elfogadott kiterjesztést és MIME-hozzárendelést.
- Új tételnél a kiválasztott fájlok útvonala a függő listán marad. A tétel mentése az első művelet. Siker után a fájlok egyenként kerülnek mentésre, külön eredménnyel. Sikertelen feltöltés a meglévő tételhez újrapróbálható.
- Meglévő tételnél a fájlok közvetlenül hozzáadhatók. A csatolmányablak megnyitást, másolatmentést, megjegyzésszerkesztést és eltávolítást kínál. Az eltávolítás a fájlt a `Torolt-dokumentumok` almappába helyezi.
- Az új fájl a kijelölt gyökérmappába kerül az eredeti névtőhöz fűzött rövid GUID-alapú utótaggal. A DB relatív útvonalat tárol. A régi almappás útvonalak továbbra is feloldhatók. A fájlmásolás ideiglenes `.part` fájlt használ, a service adatbázishiba esetén megkísérli a fájlművelet kompenzálását.
- Drive használatakor a sikeres másolás a helyi szinkronmappába írást jelenti. A másik kliens később kaphatja meg a fájlt. Hiányzó fájlnál a felület jelzi a hozzáférési hibát, és a szinkronizálás ellenőrzésére irányít.

## 6. Windows-képernyők és arculat

A [jóváhagyott látványtervek galériája](../Latvanytervek/index.html) a vizuális referencia. A tényleges megjelenést a [közös WPF téma](../TFM-ACCOUNTING.Desktop/Themes/Accounting.xaml) és a nézetek határozzák meg.

| Felület | Tartalom és viselkedés |
|---|---|
| Főablak | Sötétkék bal oldali menü, ikonok és kijelölési sáv. Tételek, Saját cégek, Partnerek, Beállítások. A költségkategóriák a Beállításokban érhetők el |
| Tételek | Felső összesítők, keresés, szűrők, gyors fülek, lapozó, műveletsáv és alsó táblázat. Partner és bizonylatszám egy cellában, állapot színes jelvényen, csatolmány ikon és vizuális lejáratjelzés |
| Új tétel, tételszerkesztés | Balra Alapadatok. Jobbra Számlaadatok vagy Vonatkozási időszak. Külön lekerekített csatolmány- és rendezéslista, alul Mégse és Mentés |
| Saját cégek, Partnerek | Kereshető, lapozható táblázat és mellette szerkesztőkártya. Aktív/inaktív állapotjelvény. A partnerűrlapon bankszámlaszám és partnertípus |
| Beállítások | Törzsadatcsoportok, lista, szerkesztő és típusfüggő működésválasztó. Innen nyílik a csatolmányok mappaválasztója |
| Csatolmányok | Fájllista, csatolás, megnyitás, másolat, megjegyzés, eltávolítás és frissítés. Külön megjegyzésablak és fájlonkénti mentési eredmény |
| Rendezések | Hátralék, lista és műveletek. Külön elrendezés a pénzmozgásnak és a jóváírás beszámításának. Visszavonás előtt megerősítés |
| Tényleges pénzmozgások | Dátumtartomány, kifizetett/visszakapott összegkártyák, táblázat |
| Megerősítő ablakok | Azonos nevű partner feloldása, valamint archiválás, visszavonás és csatolmány-eltávolítás megerősítése |

**Közös megjelenés.** Segoe UI feliratok, Segoe MDL2 Assets ikonok, sötétkék navigáció, világos kékesszürke munkafelület, türkiz elsődleges műveletek, fehér lekerekített mezők és kártyák. Az alkalmazás saját műveletgombjai a művelethez illő ikont kapnak. Mégse/Bezárás ×, Rendben pipa, Módosítás ceruza, Eltávolítás kuka, Visszavonás visszaforduló nyíl, Jóváírás beszámítása ♻. Az Előző nyila balra, a Következőé a felirat jobb oldalán legyen. A dátumválasztók közös keretet, naptárikont és üresen **Válassz dátumot** helyőrzőt használnak. Új felületeknél a meglévő `RoundedButton`, `PrimaryButton`, `Card`, `AccountingInput`, `FilterComboBox` és `RoundedListBox` erőforrásokból induljunk ki.

## 7. Fejlesztés, ellenőrzés és üzembe helyezés

**Fejlesztés.** A Visual Studio indítási projektje `TFM-ACCOUNTING.Desktop`. A verziózott fejlesztői alapbeállítás LocalDB-t használ a `TFM_ACCOUNTING_Development` adatbázissal. A [helyi inicializáló](../scripts/Initialize-LocalDatabase.ps1) migrációkat futtat erre az adatbázisra. Fejlesztői felülbírálásként a `TFM_ACCOUNTING_CONNECTION_STRING` használható. A jelszavas kapcsolatot tartsuk a forrásfán kívül.

**Ellenőrzés.** A [Verify-Foundation.ps1](../scripts/Verify-Foundation.ps1) a modellt, validációt és WPF-nézeteket ellenőrzi. Az `-Integration` kapcsoló külön LocalDB-adatbázisban futtatja az integrációs próbákat. Kiadás előtt próba az alkalmazásfiókkal: törzsadatbetöltés, mentés, tétel és rendezés, csatolmány, valamint második klienssel az adatok megjelenése.

```powershell
dotnet build TFM-ACCOUNTING.slnx -c Release -m:1
./scripts/Verify-Foundation.ps1
./scripts/Verify-Foundation.ps1 -Integration
```

**Éles Azure SQL.** Az adatbázis sémája EF-migrációval frissül adminisztrátori kapcsolaton. Az alkalmazás indulása nem futtat migrációt. Az [Azure-ApplicationRole.sql](../installer/Azure-ApplicationRole.sql) adja az alkalmazás táblaszintű jogait. A kliens külön, adatbázisszintű SQL-fiókot használ. A hálózati hozzáféréshez az engedélyezett helyszínek kimenő IP-címeit kell kezelni. A kliens titkosított kapcsolatot és kiszolgálói tanúsítvány-ellenőrzést használ.

**Telepítő.** A [Build-Installer.ps1](../scripts/Build-Installer.ps1) 64 bites, .NET futtatókörnyezetet tartalmazó csomagot ad át az [Inno Setup szkriptnek](../installer/TFM-Accounting.iss). A telepítés Windows-felhasználónként történik, Start menü bejegyzéssel és választható asztali ikonnal. Az 1.0.1 kiadás a sötétkék–türkiz TFM ikont kapta. A generált telepítő a git által figyelmen kívül hagyott `artifacts/production` mappába kerül.

Az összeállító szkript leáll, ha a kapcsolatkezelő forrásfájlban jelszóparamétert talál. A korábbi Visual Studio-próbához módosított helyi kapcsolatbeállítás helyett a kiadáshoz a verziózott, jelszómentes alapbeállítás szükséges.

```powershell
./scripts/Build-Installer.ps1 -AzureServer '<kiszolgáló>.database.windows.net' -Database '<adatbázis>' -Version '1.0.1' -InnoCompiler '<ISCC.exe elérési útja>'
```

A kiadási `azure-database.json` csak a kiszolgáló és az adatbázis nevét tartalmazza. A kliens az SQL-felhasználónevet és jelszót az aktuális Windows-felhasználó **Általános hitelesítő adatai** közül olvassa a `TFM Accounting/<kiszolgáló>/<adatbázis>` néven. Ezt első használatkor egyszer kell felvenni Windows-fiókonként. Jelszócsere esetén a bejegyzés frissítendő. A felhasználó sikeresen kipróbálta a telepített Windows-kliens Azure-kapcsolatát és az 1.0.1-es ikonos frissítést.

## 8. Android bővítés

**Egyeztetett cél.** Visual Studio, .NET 10 MAUI, Android. Az elsődleges feladat a számla fizetettségének gyors ellenőrzése és az új bejövő számla rögzítése csatolmánnyal. Nincs állandóan futó irodai szervergép.

**Javasolt felépítés.** Két új solution-projekt, `Mobile` és `Api`. A telefon HTTPS-en hív egy Azure-ban futó ASP.NET Core Web API-t. Az API a meglévő Business és Data rétegen át éri el a közös Azure SQL adatbázist. Az éles SQL-hitelesítő adat a szerveroldalon marad. Az API-hitelesítés kiválasztandó, az egyeztetés szerint Entra-fiók nélküli használatot is figyelembe kell venni.

**Javasolt mobilfolyamatok.** Számlalista partnernév/számlaszám szerinti kereséssel, nyitott/lejárt/rendezett szűrővel. A lista a határidőt, hátralékot és állapotot mutatja, a részletek a rendezéseket is. Partnernév szerinti szöveges kereséshez a jelenlegi Business tételkeresést bővíteni kell. A rögzítőűrlap megjegyezheti az utolsó saját céget, kereshető partnerlistát kínál, kamerából vagy a telefonról képet/PDF-et csatol. A számlamentés és a feltöltés eredménye külön látható. A feltöltés újrapróbálása a már mentett tételhez kötődjön.

**Csatolmánytárolási javaslat.** A meglévő fájlok Synologyn maradnak, a mobilos feltöltés privát Azure Blob Storage-ba kerül. A metaadat jelölné a tároló típusát, a Windows-kliens a felhőben tárolt fájlt is meg tudná nyitni. A jelenlegi `Attachment` modell és `AttachmentService` helyi/hálózati fájlútvonalra épül, így a több tároló és az API-s letöltés fejlesztendő.

**Nyitott döntések.** Elég-e a felhős fájl elérése a Windows-kliensből, vagy kell NAS-példány is. További döntés az API bejelentkezési módja és üzemeltetési szolgáltatása, valamint az első verzió pontos végpont- és képernyőlistája. A jelenlegi állapot terv, a Mobile és Api projektek még nem részei a solutionnek.
