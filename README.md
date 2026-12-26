# Filmy

České domácí kino pro Windows 10/11, Linux x64, macOS, Android, iPhone a iPad. Aplikace má dvě záložky, velké písmo, přehrávač VLC a ukázkový režim bez účtu. Záložky najdeš vlevo nahoře. Aktivní záložka barevně navazuje na plochu pod ní. Nastavení otevřeš ozubeným kolečkem vpravo nahoře. Funguje i klávesová zkratka **Ctrl + ,**.

![Ukázka hledání v aplikaci Filmy](docs/ukazka.png)

## iPhone a iPad

[Filmy pro iOS a iPadOS 15+](https://github.com/Viking0001/babickaFilms/releases/download/v0.5.0/Filmy-iOS-unsigned.ipa) jsou ve zkušební verzi. **IPA je nepodepsaná.** Před použitím ji musíš podepsat vlastním vývojářským certifikátem a profilem pro dané zařízení. Samotné stažení v Safari k instalaci nestačí. K dispozici je i projekt `Apple/Filmy.csproj` pro sestavení na Macu (.NET SDK a workload iOS 10.0.202, Xcode 26.3).

1. Nainstaluj [VLC pro iPhone a iPad](https://apps.apple.com/app/id650377962).
2. Klepni na **Přihlásit se na SKTorrent**, přihlas se na jeho stránce a potvrď **Hotovo**.
3. Vyber **Stáhnout**. Během stahování nech aplikaci otevřenou. Na pozadí může iOS přenosy i sdílení pozastavit.
4. Po dokončení otevři **Moje filmy → Otevřít ve VLC…** a ve sdílecí nabídce zvol VLC. Předání může vytvořit druhou kopii souboru. Přehrávání rozestahovaného filmu na iOS není podporované.

Knihovna je jen v telefonu nebo tabletu. Odstraněním aplikace smažeš i její filmy. Sdílení po dokončení je ve výchozím stavu zapnuté a může spotřebovávat mobilní data. Vypneš ho přes ozubené kolečko.

## macOS

Stáhni ZIP pro [Apple Silicon](https://github.com/Viking0001/babickaFilms/releases/download/v0.5.0/Filmy-osx-arm64.zip) nebo [Intel](https://github.com/Viking0001/babickaFilms/releases/download/v0.5.0/Filmy-osx-x64.zip), rozbal ho a přesuň **Filmy.app** do **Aplikací**. Do stejné složky nainstaluj [VLC](https://www.videolan.org/vlc/download-macosx.html). Přihlášení používá Chrome nebo Chromium. Aplikace má lokální podpis bez ověření Apple (notarizace), takže macOS může spuštění zablokovat.

## Android

[Stáhnout APK pro Android](https://github.com/Viking0001/babickaFilms/releases/download/v0.5.0/Filmy-Android-v0.5.0.apk)

První mobilní vydání pro Android 8 a novější (ARM64, ARM a x86-64).

1. Nainstaluj [VLC pro Android](https://play.google.com/store/apps/details?id=org.videolan.vlc) a jednou ho otevři.
2. Stáhni a otevři **Filmy-Android-v0.5.0.apk**. Pokud se Android zeptá, povol instalaci z použitého prohlížeče nebo správce souborů.
3. Ve Filmech se přihlas přes stránku SKTorrentu. V **Hledat film** vyber film a v **Moje filmy** klepni na **Přehrát ve VLC**. Přehrávání během stahování může čekat na chybějící části videa.

Aplikace zobrazuje plakáty, dostupnost, velikost a odhad zbývajícího času. Sdílení po stažení je výchozí a spotřebovává data i na pozadí. Vypneš ho přes ozubené kolečko v nastavení. Android může přenosy na pozadí časově omezit.

**Při odinstalaci se smažou i stažené filmy.** Pro aktualizaci nainstaluj novou verzi přes stávající. Telefon má vlastní knihovnu. Samostatné soubory titulků se do VLC automaticky nepředávají. Volitelný vzdálený zdroj Torznab vyžaduje HTTPS.

Pro vlastní sestavení použij .NET 10 s workloadem `android`, JDK 21 a Android SDK 36. V kořeni projektu spusť `dotnet build Mobile/Mobile.csproj -c Release`. Vlastní sestavení má jiný podpis než veřejné APK.

## Pro babičku na počítači

1. Na ploše otevři **Filmy**.
2. V **Hledat film** se po připojení zdroje objeví až 50 nově přidaných filmů. Pro konkrétní film napiš název a stiskni **Hledat** nebo Enter. Pro návrat k novinkám vymaž název a stiskni **Hledat**.
3. Vyber **Stáhnout a pustit**. Film najdeš v **Moje filmy**. Jakmile bude připravený, sám se spustí. Když nechceš čekat, zvol **Pustit později**.
4. Příště stačí **Moje filmy → Přehrát**. Video se otevře ve VLC přes celou obrazovku. Mezerník pozastaví nebo obnoví přehrávání. Pro návrat do Filmů zavři VLC pomocí **Alt + F4**.
5. **Smazat** vyžaduje potvrzení. Odstraní celý balíček filmu včetně titulků.

V záložce **Hledat film** má rozestahovaný film světle modrou kartu s nápisem **Stahuje se**. Po dokončení se karta změní na zelenou a tlačítkem **Přehrát** můžeš film rovnou spustit.

Velikost u názvu filmu udává objem celého balíčku včetně dalších souborů. Při stahování ji aplikace upřesní podle torrentu. Zbývající čas odhaduje podle rychlosti přenosu a při nulové rychlosti ho skryje.

V nabídce **Řazení** můžeš seřadit zobrazené výsledky podle velikosti nebo dostupnosti oběma směry. Sloupky ukazují, kolik lidí sdílí celý film. Červená znamená 0–3, žlutá 4–10 a zelená 11 a více. Šedé sloupky značí neznámou dostupnost. Neznámé hodnoty jsou při řazení vždy poslední. U aktivních přenosů se ukazatel i řazení řídí počtem připojených seederů.

Když zdroj hlásí nula seederů, karta zešedne a zobrazí **Nedostupný**. Přenos přesto můžeš spustit tlačítkem **Zkusit stáhnout**. Během stahování ukazuje MonoTorrent počet přímo připojených seederů. I při nule mohou části filmu poskytovat další uživatelé, kteří ještě nemají celý soubor. Už stažené filmy můžeš přehrávat dál.

### Plakáty filmů

Ve výsledcích i v knihovně se plakáty viditelných filmů načítají automaticky bez klíče API. Aplikace odešle název filmu službě Cinemeta, podle roku vybere odpovídající vydání a obrázek získá z images.metahub.space. Přihlášení ke SKTorrentu ani odkaz na torrent těmto službám neposílá. Náhledy uchovává v paměti po dobu běhu aplikace. Během načítání a při nedostupnosti plakátu se místo něj zobrazí ikona filmového pásu.

## Windows 10 a 11 (x64)

Zavři předchozí verzi. V běžném PowerShellu pod účtem, který bude aplikaci používat, spusť:

```powershell
irm https://raw.githubusercontent.com/Viking0001/babickaFilms/main/install.ps1 | iex
```

Alternativně stáhni [install.bat](https://github.com/Viking0001/babickaFilms/releases/latest/download/install.bat) a otevři dvojklikem. Příkaz i BAT spouštějí vzdálený kód. Před spuštěním můžeš [zkontrolovat skript](https://github.com/Viking0001/babickaFilms/blob/main/install.ps1). Vydání není podepsané certifikátem Windows.

Instalátor stáhne poslední [vydání](https://github.com/Viking0001/babickaFilms/releases/latest) včetně .NET, přenosný VLC od VideoLAN a samostatný Jackett. Kontroluje SHA-256, připraví novou verzi v dočasné složce, vymění program v `%LOCALAPPDATA%\BabickaFilms\app` a vytvoří zástupce **Filmy**. Potřebuje internet a systémový PowerShell 5.1. Node.js, qBittorrent, VLC ani vývojové SDK se zvlášť neinstalují.

Konfigurace a SQLite jsou v `%APPDATA%\BabickaFilms`. Klíč chrání Windows DPAPI pro aktuální účet. Jackett používá vlastní nastavení v `%ProgramData%\Jackett`. Výchozí úložiště filmů je `%USERPROFILE%\Videos\Filmy`.

## Linux x64

Pro Linux Mint, Ubuntu a Debian s grafickým prostředím a X11 nebo XWayland:

```bash
curl -fsSL https://raw.githubusercontent.com/Viking0001/babickaFilms/main/install.sh -o install.sh && bash install.sh
```

Skript vyžaduje curl. Pokud chybí VLC nebo xdg-user-dirs, použije sudo a apt. Na ostatních distribucích předem připrav VLC 3 s libvlc a moduly, curl, tar, xdg-user-dirs a běžné knihovny pro grafické aplikace .NET. Nespouštěj celý skript jako root. Některá prostředí vyžadují první potvrzení důvěry zástupci.

Program najdeš v `~/.local/share/babicka-films/app/Filmy`, data v `~/.config/BabickaFilms`, Jackett v `~/.config/Jackett` a filmy v `~/Videos/Filmy`. Cesty k datům respektují XDG. Na Linuxu je klíč v souboru s oprávněními 600, bez šifrování. Chraň celý uživatelský profil včetně záloh a metadat torrentů, která mohou obsahovat soukromé adresy.

## První přihlášení

1. V záložce **Hledat film** klikni na **Přihlásit se na SKTorrent**.
2. V samostatném okně se přihlas na **sktorrent.eu**. Po přihlášení se okno samo zavře a Filmy načtou novinky nebo výsledky rozepsaného hledání.

Aplikace použije Edge na Windows nebo Chromium či Chrome na Linuxu. Pokud je nenajde, při prvním přihlášení stáhne Chromium. Heslo zadáváš přímo na webu. Filmy ukládají relaci do `sktorrent.session` ve složce nastavení. Na Windows ji chrání DPAPI, na Linuxu je soubor nešifrovaný s oprávněním 600. V **Ctrl + ,** můžeš vybrat **Zapomenout přihlášení na sktorrent.eu**. Po vypršení relace se přihlas znovu.

### Nastavení správce

Výchozí adresa s prázdným klíčem používá uloženou relaci. Pokud chybí, aplikace zkusí už nastavený místní [Jackett](https://github.com/Jackett/Jackett). Pro účet na sktorrent.org otevři přes **Ctrl + , → Otevřít místní Jackett** a v **Add Indexer** nastav **SkTorrent.org**. Pokud máš v Jackettu obě domény, přednost má sktorrent.eu.

Přes **Ctrl + ,** lze zvolit složku pro nové filmy, rychlost (0 bez omezení), systémový přehrávač nebo ukázkový režim bez účtu. Ten používá smyšlené filmy a simulované stahování. U starého výchozího profilu bez nastavené složky a klíče se automaticky zapne živé hledání. Pokud sis ukázkový režim uložil ručně, vypni ho v nastavení.

### Vlastní Jackett nebo Prowlarr

Přidej a otestuj indexer ve své službě. U Prowlarru použij Torznab URL konkrétního indexeru (např. `http://127.0.0.1:9696/1/api`, číslo nahraď ID indexeru) a klíč v **Settings → General → Security**. Aplikace přijímá magnetické odkazy a odkazy ke stažení ze stejného původu jako API. Zapni předávání souboru přes indexer a zkontroluj shodu názvu hostitele, protokolu a portu. Pro vzdálený server použij HTTPS s důvěryhodným certifikátem. Porty nevystavuj do internetu. Automatické spuštění se týká jen lokálního Jackettu na portu 9117. Vlastní službu spravuješ sám.

### Chování při stahování

MonoTorrent upřednostňuje části potřebné pro přehrávání. Z vícesouborového balíčku se přehrává největší podporované video, stahuje se celý balíček. Sleduj volné místo. Plynulost závisí na rychlosti zdroje, dostupnosti částí a formátu. Pokud načtení trvá déle než dvě minuty, zkus **Přehrát** později. Při zavření se přenosy zastaví, po otevření se v ostrém režimu obnoví. V **Ctrl + ,** je ve výchozím stavu zapnutá volba **Sdílet filmy po stažení (seedovat)**. Po spuštění aplikace se obnoví také sdílení hotových filmů s dostupnými metadaty. Když volbu vypneš a klikneš na **Uložit**, sdílení hotových filmů se zastaví. Rozestahované filmy se dál stahují a mohou přitom odesílat už stažené části. Po dokončení se jejich přenos zastaví. Ověř pravidla zdroje včetně povolených klientů a požadované doby sdílení.

Filmy spouštějí samostatný [VLC media player](https://github.com/videolan/vlc) s jeho vlastním ovládáním. Hotové video otevřou přímo, rozestahované přes místní HTTP stream MonoTorrentu na 127.0.0.1. Při sledování rozestahovaného filmu ponech aplikaci Filmy otevřenou. Vedle videa preferuje české titulky jako `Film.cz.srt`, potom `Film.srt`. Pro české znaky použij UTF-8. Titulky stažené až během přehrávání načteš opětovným otevřením filmu. Systémový přehrávač používá vlastní nastavení titulků.

## Aktualizace a odinstalace

Zavři Filmy a zopakuj instalační příkaz. Program a přibalený Jackett se nahradí, existující konfigurace a knihovna zůstanou. Složku filmů vždy umísti mimo instalační adresář. Nevkládej vlastní soubory do podsložek jednotlivých stažených filmů.

Pro odinstalaci zavři Filmy, smaž zástupce na ploše a výše uvedenou složku programu `app`. Data, filmy a konfiguraci Jackettu můžeš ponechat. Chceš-li je odstranit, zkontroluj nejprve umístění a zálohu. Jackett může být sdílený s jinou aplikací. Na Linuxu zůstává systémový VLC nainstalovaný.

## Vývoj

Použij .NET SDK 10. Na Linuxu je pro přehrávání potřeba systémový VLC. Při vývoji na Windows nainstaluj VLC x64 do výchozí složky. Instalátor aplikace stahuje vlastní přenosnou kopii VLC. Z kořene repozitáře:

```bash
dotnet restore
dotnet run --project Filmy
dotnet run --project Tests
```

Online kontrolu plakátů spustíš příkazem `dotnet run --project Tests -- --posters`.

Testovací program používá Avalonii bez obrazovky, vlastní XML a lokálně vytvořený torrent s testovacími daty. Nevyžaduje účet. Pro ověření obou cest přehrávání nastav proměnnou prostředí `FILMY_TEST_MKV` na cestu ke krátkému testovacímu MKV o délce 2 až 10 sekund. Pro vývoj s vlastním Jackettem jej spusť zvlášť. Příklad konfigurace je v [config.example.json](config.example.json). Nikdy do repozitáře nekopíruj živou konfiguraci, databázi, odkazy ke stažení ani metadata.

- [Avalonia](https://github.com/AvaloniaUI/Avalonia) zajišťuje UI v C#.
- Rozhraní `ICatalog` odděluje ukázková data od Torznab XML přes [Jackett](https://github.com/Jackett/Jackett) nebo [Prowlarr](https://github.com/Prowlarr/Prowlarr).
- [MonoTorrent](https://github.com/alanmcgovern/monotorrent) řeší přenosy, Microsoft.Data.Sqlite knihovnu a [VLC](https://github.com/videolan/vlc) přehrávání.
- GitHub Actions spouští testy na Windows a Linuxu. Tag ve tvaru `v1.0.0` spustí také `bash package.sh` a zveřejnění archivů a kontrolních součtů. Pro lokální sestavení balíčků použij Linux s nástroji zip, tar a sha256sum.

Vlastní kód je pod [licencí MIT](LICENSE). Závislosti mají vlastní licence. Aplikace neposkytuje obsah ani účty. Používej ji pouze pro filmy, které smíš stahovat i sdílet, například vlastní zálohy nebo volně šiřitelné snímky.
