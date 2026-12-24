# Filmy

České domácí kino pro Windows 10/11 a Linux x64. Aplikace má dvě záložky, velké písmo, vestavěný přehrávač a ukázkový režim bez účtu. Nastavení se otevře přes **Ctrl + ,**.

![Ukázka hledání v aplikaci Filmy](docs/ukazka.png)

## Pro babičku

1. Na ploše otevři **Filmy**.
2. V **Hledat film** se po připojení zdroje objeví až 50 nově přidaných filmů. Pro konkrétní film napiš název a stiskni **Hledat** nebo Enter. Pro návrat k novinkám vymaž název a stiskni **Hledat**.
3. Vyber **Stáhnout a pustit**. Film najdeš v **Moje filmy**. Jakmile bude připravený, sám se spustí. Když nechceš čekat, zvol **Pustit později**.
4. Příště stačí **Moje filmy → Přehrát**. Tlačítko **Zpět** zavře přehrávač.
5. **Smazat** vyžaduje potvrzení. Odstraní celý balíček filmu včetně titulků.

## Windows 10 a 11 (x64)

Zavři předchozí verzi. V běžném PowerShellu pod účtem, který bude aplikaci používat, spusť:

```powershell
irm https://raw.githubusercontent.com/Viking0001/babickaFilms/main/install.ps1 | iex
```

Alternativně stáhni [install.bat](https://github.com/Viking0001/babickaFilms/releases/latest/download/install.bat) a otevři dvojklikem. Příkaz i BAT spouštějí vzdálený kód. Před spuštěním můžeš [zkontrolovat skript](https://github.com/Viking0001/babickaFilms/blob/main/install.ps1). Vydání není podepsané certifikátem Windows.

Instalátor stáhne poslední [vydání](https://github.com/Viking0001/babickaFilms/releases/latest) včetně .NET a libVLC a samostatný přenosný Jackett. Kontroluje SHA-256, připraví novou verzi v dočasné složce, vymění program v `%LOCALAPPDATA%\BabickaFilms\app` a vytvoří zástupce **Filmy**. Potřebuje internet a systémový PowerShell 5.1. Node.js, qBittorrent, VLC ani vývojové SDK se zvlášť neinstalují.

Konfigurace a SQLite jsou v `%APPDATA%\BabickaFilms`. Klíč chrání Windows DPAPI pro aktuální účet. Jackett používá vlastní nastavení v `%ProgramData%\Jackett`. Výchozí úložiště filmů je `%USERPROFILE%\Videos\Filmy`.

## Linux x64

Pro Linux Mint, Ubuntu a Debian s grafickým prostředím a X11 nebo XWayland:

```bash
curl -fsSL https://raw.githubusercontent.com/Viking0001/babickaFilms/main/install.sh -o install.sh && bash install.sh
```

Skript vyžaduje curl. Pokud chybí VLC nebo xdg-user-dirs, použije sudo a apt. Na ostatních distribucích předem připrav VLC 3 s libvlc a moduly, curl, tar, xdg-user-dirs a běžné knihovny pro grafické aplikace .NET. Nespouštěj celý skript jako root. Některá prostředí vyžadují první potvrzení důvěry zástupci.

Program najdeš v `~/.local/share/babicka-films/app/Filmy`, data v `~/.config/BabickaFilms`, Jackett v `~/.config/Jackett` a filmy v `~/Videos/Filmy`. Cesty k datům respektují XDG. Na Linuxu je klíč v souboru s oprávněními 600, bez šifrování. Chraň celý uživatelský profil včetně záloh a metadat torrentů, která mohou obsahovat soukromé adresy.

## První nastavení pro správce

Aplikace začíná v **ukázkovém režimu**. Vyhledej třeba „řeky“. Průběh je simulovaný, nic se nestahuje a ukázkový film nemá video. Pro běžný provoz:

1. Otevři **Ctrl + ,** a klikni na **Otevřít místní Jackett**. Spustí se lokální služba na [127.0.0.1:9117](http://127.0.0.1:9117/). Pokud už běží, aplikace ji ponechá běžet i po zavření.
2. V Jackettu vyber **Add Indexer** a vyhledej správnou doménu. Pro sktorrent.eu se definice jmenuje **Sk-CzTorrent** (`sktorrent`), pro sktorrent.org **SkTorrent-org** (`sktorrent-org`). Přístupové údaje vyplň jen v Jackettu podle jeho formuláře, ulož a spusť **Test**. Případné další ověření určuje zdroj.
3. Zkopíruj **Copy Torznab Feed** a **API Key** do odpovídajících polí aplikace. Použij celou adresu končící na `/api`, bez parametrů za otazníkem. Například `http://127.0.0.1:9117/api/v2.0/indexers/sktorrent/results/torznab/api`.
4. Vypni ukázkový režim, případně změň složku pro nové filmy, rychlost (0 bez omezení) či systémový přehrávač pro hotová videa. Klikni **Uložit**. Změnu limitu u už běžících přenosů zajistí restart.
5. Vyzkoušej hledání. Pokud nefunguje, ověř v prohlížeči dostupnost a test indexeru, adresu, klíč a filmovou kategorii 2000.

### Vlastní Jackett nebo Prowlarr

Přidej a otestuj indexer ve své službě. U Prowlarru použij Torznab URL konkrétního indexeru (např. `http://127.0.0.1:9696/1/api`, číslo nahraď ID indexeru) a klíč v **Settings → General → Security**. Aplikace přijímá magnetické odkazy a odkazy ke stažení ze stejného původu jako API. Zapni předávání souboru přes indexer a zkontroluj shodu názvu hostitele, protokolu a portu. Pro vzdálený server použij HTTPS s důvěryhodným certifikátem. Porty nevystavuj do internetu. Automatické spuštění se týká jen lokálního Jackettu na portu 9117. Vlastní službu spravuješ sám.

### Chování při stahování

MonoTorrent upřednostňuje části potřebné pro přehrávání. Z vícesouborového balíčku se přehrává největší podporované video, stahuje se celý balíček. Sleduj volné místo. Plynulost závisí na rychlosti zdroje, dostupnosti částí a formátu. Pokud načtení trvá déle než dvě minuty, zkus **Přehrát** později. Při zavření se přenosy zastaví, po otevření se v ostrém režimu obnoví. Dokončené přenosy mohou do zavření sdílet data. Ověř pravidla zdroje včetně povolených klientů a požadované doby sdílení.

Vestavěný VLC podporuje MKV, AVI, MP4 a další formáty. Vedle videa preferuje české titulky jako `Film.cz.srt`, potom `Film.srt`. Pro české znaky použij UTF-8. Titulky stažené až během přehrávání načteš opětovným otevřením filmu. Systémový přehrávač používá vlastní nastavení titulků.

## Aktualizace a odinstalace

Zavři Filmy a zopakuj instalační příkaz. Program a přibalený Jackett se nahradí, existující konfigurace a knihovna zůstanou. Složku filmů vždy umísti mimo instalační adresář. Nevkládej vlastní soubory do podsložek jednotlivých stažených filmů.

Pro odinstalaci zavři Filmy, smaž zástupce na ploše a výše uvedenou složku programu `app`. Data, filmy a konfiguraci Jackettu můžeš ponechat. Chceš-li je odstranit, zkontroluj nejprve umístění a zálohu. Jackett může být sdílený s jinou aplikací. Na Linuxu zůstává systémový VLC nainstalovaný.

## Vývoj

Použij .NET SDK 10. Na Linuxu je pro přehrávání potřeba systémový VLC. Na Windows dodává knihovny balíček VideoLAN.LibVLC.Windows. Z kořene repozitáře:

```bash
dotnet restore
dotnet run --project Filmy
dotnet run --project Tests
```

Testovací program používá Avalonii bez obrazovky, vlastní XML a lokálně vytvořený torrent s testovacími daty. Nevyžaduje účet. Pro vývoj s vlastním Jackettem jej spusť zvlášť. Příklad konfigurace je v [config.example.json](config.example.json). Nikdy do repozitáře nekopíruj živou konfiguraci, databázi, odkazy ke stažení ani metadata.

- [Avalonia](https://github.com/AvaloniaUI/Avalonia) zajišťuje UI v C#.
- Rozhraní `ICatalog` odděluje ukázková data od Torznab XML přes [Jackett](https://github.com/Jackett/Jackett) nebo [Prowlarr](https://github.com/Prowlarr/Prowlarr).
- [MonoTorrent](https://github.com/alanmcgovern/monotorrent) řeší přenosy, Microsoft.Data.Sqlite knihovnu a [LibVLCSharp](https://github.com/videolan/libvlcsharp) přehrávání.
- GitHub Actions spouští testy na Windows a Linuxu. Tag ve tvaru `v1.0.0` spustí také `bash package.sh` a zveřejnění archivů a kontrolních součtů. Pro lokální sestavení balíčků použij Linux s nástroji zip, tar a sha256sum.

Vlastní kód je pod [licencí MIT](LICENSE). Závislosti mají vlastní licence. Aplikace neposkytuje obsah ani účty. Používej ji pouze pro filmy, které smíš stahovat i sdílet, například vlastní zálohy nebo volně šiřitelné snímky.
