# Pubblicare su GitHub e fare l'exe portable

## 1. Prima di pubblicare
- Apri `LICENSE` e sostituisci `<INSERISCI IL TUO NOME>` col nome che vuoi mostrare (o un nickname).
- Controlla che nella cartella non ci siano dati tuoi: il log non è nella cartella del progetto, e `.gitignore` esclude `bin`, `obj` e `publish`.
- Conviene pubblicare quando hai verificato che funziona: nel README c'è scritto che è un prototipo. Questa guida (`PUBBLICARE-SU-GITHUB.md`) puoi non caricarla.

## 2. Crea il repository
1. Vai su github.com, accedi, poi **New repository**.
2. Nome: `dual-desktop-mirror`. Visibilità: **Public**. **Non** spuntare "Add a README" (c'è già).
3. Description: `Dual Desktop Mirror - mirror (duplicate) Windows 11 desktop icons on the second monitor, dual monitor desktop icons`.
4. Dopo la creazione, ingranaggio accanto a *About* → **Topics**: `windows-11` `dual-desktop` `desktop-mirror` `mirror-desktop` `desktop-icons`
   `dual-monitor` `multi-monitor` `second-monitor` `duplicate-desktop-icons` `dotnet` `winforms`.

## 3. Carica il codice
**Con GitHub Desktop (più facile)**: installalo, *File → Add local repository* e scegli la cartella `DualDesktopMirror`
(se chiede di creare il repository, accetta), poi **Publish repository**.

**Dal browser, senza installare nulla**: nella pagina del repository appena creato clicca *uploading an existing file*, trascina dentro **tutto il contenuto** della cartella `DualDesktopMirror` (cartelle comprese, e anche `.github`: serve per l'exe automatico), poi **Commit changes**. Per l'exe: *Releases → Create a new release → Choose a tag*, scrivi `v0.5.3`, *Create new tag*, poi **Publish release**.

**Da terminale** (nella cartella del progetto; installa Git con `winget install Git.Git` se manca):
```
git init
git add .
git commit -m "Prima versione"
git branch -M main
git remote add origin https://github.com/TUO-NOME-UTENTE/dual-desktop-mirror.git
git push -u origin main
```
Alla prima volta si apre il browser per accedere a GitHub.

## 4. Exe portable
**In locale**: doppio clic su `publish-portable.cmd` → `publish-portable\DualDesktopMirror.exe` è un file unico, senza installazione
(pesa qualche decina di MB perché contiene il runtime .NET).

**Su GitHub, in automatico**: dalla cartella del progetto
```
git tag v0.5.3
git push origin v0.5.3
```
Nella scheda **Actions** parte la compilazione; a fine lavoro, in **Releases** trovi `DualDesktopMirror.exe` da scaricare.
Se Actions dà errore, mandami il testo dell'errore.

## 5. Avvio con Windows
**Come servizio (consigliato)**: con l'exe compilato, doppio clic su `install-service.cmd` (chiede i permessi di amministratore). Lo trovi in *Servizi*
come "Dual Desktop Mirror". Per toglierlo: `uninstall-service.cmd`.
**Come attività all'accesso**: `install-startup.cmd` e `uninstall-startup.cmd`. Per fermarlo al volo: `stop.cmd`.

## 6. Contro l'effetto "virus"
L'exe non è firmato digitalmente (serve un certificato a pagamento), quindi SmartScreen o l'antivirus possono avvisare. Aiuta: icona e descrizione già incluse,
codice pubblico, exe compilato da GitHub Actions (non dal tuo PC), e puoi caricare l'exe su virustotal.com e linkare il risultato nel README.
