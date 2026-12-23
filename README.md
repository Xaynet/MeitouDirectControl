# Meitou Direct Control

Mod per [MeitouClient](https://github.com/VlcekM/MeitouClient) (Kenshi): muovi il personaggio con WASD e blocchi la visuale in terza persona dietro di lui.

> **Versione 0.1.1, non ancora provata in gioco.** Compila contro Meitou 0.46.2; sono stati provati solo i calcoli di visuale e movimento.

## Installazione

1. Scarica `MeitouDirectControl-<versione>.zip` dalla pagina [Releases](https://github.com/Xaynet/MeitouDirectControl/releases) ed estrailo in `Kenshi/mods/`: deve risultare `Kenshi/mods/MeitouDirectControl/meitou.json`.
2. Attiva il mod nel launcher di Meitou e avvia il gioco con **Main menu**, poi carica la partita dal menu. La prima volta non usare **Continue**: riparte con i soli mod registrati nel salvataggio. Dopo aver salvato con il mod attivo, Continue funziona.
3. Seleziona un tuo personaggio e premi **G**.

Se qualcosa non va, i messaggi del mod sono in `log.txt`, accanto all'eseguibile di Meitou.

## Comandi

| Tasto | Azione |
|---|---|
| G | Attiva o spegne il controllo diretto |
| W A S D | Muovi il personaggio rispetto alla visuale (sono i tasti della camera impostati nel gioco) |
| Mouse, rotella | Gira la visuale, avvicina o allontana |
| Q / E | Gira la visuale da tastiera |
| Alt (tenuto) | Libera il puntatore |
| Tasto destro | I comandi del gioco (attacca, parla, raccogli) su cio' che sta sotto il mirino |
| Z | Cammina o corri |
| U | Avanza da solo; W o S lo interrompono |
| N | Aggancia la visuale al bersaglio davanti a te, o lo sgancia |
| Shift+X | Spalla destra, sinistra, centro |
| Shift+C | Furtivita' |

I tasti del mod si cambiano nella pagina Controls. Sensibilita', campo visivo, altezza, spalla e collisioni sono nella pagina Mods delle impostazioni.
Selezionando un altro personaggio (ritratto o tasti numerici) si passa a controllare lui.

## Limiti

- Il movimento usa gli ordini del gioco: davanti a un ostacolo il personaggio puo' aggirarlo invece di fermarsi.
- Muoversi annulla l'ordine in corso, anche un attacco. Il combattimento resta quello automatico di Kenshi.
- In multiplayer server e giocatori devono avere tutti lo stesso mod.
- Windows e Linux. Su macOS non e' supportato.
- Usa alcune parti interne di Meitou: dopo un aggiornamento del gioco puo' servire ricompilarlo o correggerlo.

## Compilare

Serve l'SDK .NET 11.

```
dotnet build src/MeitouDirectControl.csproj -c Release
dotnet run --project tests/ControlMath.Tests.csproj
```

Il mod pronto finisce in `dist/MeitouDirectControl`. Per un'altra versione del gioco aggiungi `-p:MeitouVersion=x.y.z`.

## Licenza

GPL-3.0-or-later, come MeitouClient. Vedi [LICENSE](LICENSE).
