# VisioTrekking

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)
![MAUI](https://img.shields.io/badge/.NET%20MAUI-Android%20%7C%20iOS-512BD4)
![Stato](https://img.shields.io/badge/stato-sperimentale-orange)

**VisioTrekking** è un'app per smartphone che mostra un tracciato **GPX** in **realtà aumentata**: la camera inquadra ciò che hai davanti e, se ti trovi lungo il percorso, disegna una **linea rossa** sopra il sentiero. Serve a seguire un'escursione senza perdere la traccia.

Il progetto nasce nell'ambito delle attività di [Slow Trekking](https://www.slowtrekking.it), associazione culturale che organizza escursioni in Langa e Roero.

<img src="VisioTrekking/assets/VisioTrekking.png" alt="VisioTrekking app per smartphone che mostra un tracciato GPX in realtà aumentata" />

> ⚠️ **Stato del progetto: sperimentale.** Il codice non è ancora stato validato sul campo su un'ampia gamma di dispositivi. Vedi [Limiti noti](#limiti-noti).

---

## Funzionalità

- Caricamento di file **GPX** (`trkpt` oppure `rtept`) dal telefono.
- **Linea rossa continua** in prospettiva sopra l'immagine della camera:
  - arrotondata con una spline (Catmull-Rom),
  - più larga vicino all'utente, sempre più sottile con la distanza,
  - con bordo bianco per restare visibile su ogni sfondo,
  - che segue le variazioni di quota del tracciato.
- **Stato in tempo reale**: «Sei sul sentiero» oppure «Fuori percorso: X m», con km percorsi, km mancanti e precisione del GPS.
- **Freccia direzionale** verso il sentiero quando si esce dal percorso.
- **Minimappa** in alto a destra con il percorso completo (Nord in alto) e un punto che indica la posizione dell'utente.
- **Impostazioni** regolabili: campo visivo della camera, distanza di visualizzazione, soglia «fuori percorso», altezza degli occhi, declinazione magnetica.
- **Modalità simulazione**: posiziona l'utente sul punto di partenza per provare l'app a casa.
- Schermo sempre acceso durante l'uso.

## Come funziona

Non usa librerie di AR esterne: la proiezione è calcolata direttamente.

1. **GPS** (`Geolocation`) fornisce la posizione dell'utente.
2. I punti del GPX vengono convertiti in coordinate locali in metri (x = Est, y = Nord, z = quota relativa) con origine nell'utente.
3. Il **sensore di orientamento** (`OrientationSensor`) fornisce la rotazione del telefono; su iOS il Nord viene agganciato alla bussola (`Compass`).
4. Ogni punto viene ruotato nel sistema di riferimento della camera e proiettato con un modello a foro stenopeico (`x' = f·X/Z`, `y' = f·Y/Z`).
5. La linea viene disegnata da un `GraphicsView` trasparente sovrapposto all'anteprima della camera (`CameraView` di CommunityToolkit.Maui).

La quota dell'utente non viene presa dal GPS (troppo imprecisa): si usa come riferimento la quota del punto di tracciato più vicino.

## Requisiti

- **Visual Studio 2026** con il carico di lavoro *.NET Multi-platform App UI development* (.NET 10).
- Un **dispositivo reale** Android (consigliato) o iOS. L'emulatore non ha sensori e camera adatti.
- Per iOS: un **Mac** collegato a Visual Studio (*Pair to Mac*) e un account Apple Developer.

Pacchetti NuGet principali:

| Pacchetto | Versione |
|---|---|
| CommunityToolkit.Maui | 13.0.0 |
| CommunityToolkit.Maui.Camera | 3.0.0 |

Se le versioni non risultano compatibili con la tua installazione di .NET, aggiornale da NuGet.

## Compilare ed eseguire

```bash
git clone https://github.com/<tuo-utente>/VisioTrekking.git
```

1. Apri `VisioTrekking.sln` in Visual Studio.
2. Scegli come destinazione un dispositivo Android collegato (con il debug USB attivo).
3. Premi **F5**.

Da riga di comando:

```bash
dotnet build VisioTrekking/VisioTrekking.csproj -f net10.0-android
```

## Utilizzo

1. Avvia l'app e tocca **Scegli un file GPX**.
2. Tocca **Avvia la realtà aumentata** e consenti l'accesso a camera, posizione e sensori.
3. Tieni il telefono **in verticale**, davanti a te.
4. Se la linea appare spostata, ruota il telefono a forma di «8» per calibrare la bussola e regola il **campo visivo** dalle impostazioni finché la linea combacia con il sentiero reale.

Per provare l'app a casa, attiva **Simula posizione sul punto di partenza** nelle impostazioni.

### Impostazioni

| Impostazione | Descrizione | Predefinito |
|---|---|---|
| Campo visivo | Angolo di visione della camera (sul lato lungo dello schermo) | 65° |
| Distanza di visualizzazione | Fino a che distanza si disegna il tracciato | 150 m |
| Soglia fuori percorso | Distanza oltre cui compare l'avviso e la freccia | 25 m |
| Altezza degli occhi | Altezza della camera dal suolo | 1,5 m |
| Declinazione magnetica | Correzione dal Nord magnetico al Nord vero | +4° |
| Inverti orientamento | Da attivare se la linea si muove al contrario | disattivo |

## Struttura del progetto

```
VisioTrekking.sln
VisioTrekking/
├── ArEngine.cs        posizione, orientamento, proiezione, disegno e minimappa
├── GpxTrack.cs        lettura del GPX e distanze
├── MainPage.xaml      schermata iniziale, vista AR, impostazioni
├── MainPage.xaml.cs   permessi, sensori, ciclo di aggiornamento
├── MauiProgram.cs     avvio e registrazione di CommunityToolkit
└── Platforms/         manifest, permessi e configurazione Android / iOS
```

## Limiti noti

- **Precisione**: il GPS dei telefoni ha un errore di qualche metro e la bussola di qualche grado. La linea indica la **direzione** del sentiero, non la sua posizione esatta.
- **Orientamento**: la gestione dei sensori differisce tra Android e iOS e va verificata sul campo. Se la linea si muove al contrario, usa «Inverti orientamento».
- **Campo visivo** della camera da calibrare a mano per ogni dispositivo.
- **Declinazione magnetica** impostata manualmente (il valore predefinito è indicativo per il Piemonte).
- Funziona solo con il telefono **in verticale**.
- L'API di `CommunityToolkit.Maui.Camera` cambia spesso tra le versioni: potrebbero servire piccoli adattamenti.
- Icona e splash screen non sono ancora inclusi.

## Sicurezza

VisioTrekking è un **ausilio all'orientamento** e non sostituisce mappa, bussola e preparazione. In montagna non affidarti mai a un solo strumento, controlla le condizioni meteo e porta con te un power bank: GPS e camera consumano molta batteria.

## Idee per il futuro

- Apertura dei file `.gpx` direttamente da altre app (e-mail, WhatsApp, ecc.).
- Archivio dei percorsi salvati sul telefono.
- Punti di interesse (POI) letti dal GPX.
- Frecce di direzione di marcia lungo il tracciato.
- Minimappa che ruota in base alla direzione dello sguardo.
- Lettura automatica del campo visivo della camera.
- Icona, splash screen e localizzazione in più lingue.

## Contribuire

Segnalazioni e proposte sono benvenute: apri una *issue* descrivendo il problema (indica modello del telefono e versione del sistema operativo) oppure invia una *pull request*.

## Licenza

MIT

## Autore

Realizzato per [Slow Trekking](https://www.slowtrekking.it) – escursioni in Langa e Roero.
