# VisioTrekking (.NET MAUI, C# + XAML)
Realtà aumentata per tracciati GPX: camera + GPS + sensori, linea rossa continua in prospettiva e minimappa.

## Come aprirlo
1. Visual Studio 2026 con il carico di lavoro ".NET Multi-platform App UI development" (.NET 10).
2. Apri `VisioTrekking.sln`, scegli un dispositivo Android reale e premi F5.
3. iOS: serve un Mac collegato (Pair to Mac) e un profilo Apple Developer.

## Note
- Se i pacchetti NuGet CommunityToolkit.Maui / .Camera non sono compatibili con la tua versione di .NET, aggiornali da NuGet.
- Icona e splash non sono inclusi: aggiungili con MauiIcon / MauiSplashScreen nel .csproj.
- Calibra il "Campo visivo" sul tuo telefono finché la linea combacia col sentiero.
