# Meitou Direct Control

Mod per [MeitouClient](https://github.com/VlcekM/MeitouClient) (Kenshi): muovi il personaggio con WASD e blocchi la visuale in terza persona dietro di lui.

> **Versione 0.14.0.** Movimento, visuale, scale, mirino, tasto Interagisci, lista delle azioni, bersaglio, tenuta, interfaccia pulita, bussola, frecce degli attaccanti, camera viva, ruota delle azioni e loot rapido sono stati provati in gioco; bersaglio successivo in parte; mandare un compagno a minare e' stato provato; gli altri ordini, il cambio di personaggio e l'elenco della squadra sono ancora da provare. Compilata contro Meitou 0.46.2.

## Installazione

1. Scarica `MeitouDirectControl-<versione>.zip` dalla pagina [Releases](https://github.com/Xaynet/MeitouDirectControl/releases) ed estrailo in `Kenshi/mods/`: deve risultare `Kenshi/mods/MeitouDirectControl/meitou.json`.
2. Attiva il mod nel launcher di Meitou e avvia il gioco con **Main menu**, poi carica la partita dal menu. La prima volta non usare **Continue**: riparte con i soli mod registrati nel salvataggio. Dopo aver salvato con il mod attivo, Continue funziona.
3. Seleziona un tuo personaggio e premi **G**: un avviso dice la versione del mod in uso.

Se qualcosa non va, i messaggi del mod sono in `log.txt`, accanto all'eseguibile di Meitou.

## Comandi

| Tasto | Azione |
|---|---|
| G | Attiva o spegne il controllo diretto |
| W A S D | Muovi il personaggio rispetto alla visuale (sono i tasti della camera impostati nel gioco) |
| Mouse, rotella | Gira la visuale, avvicina o allontana |
| E | Interagisci con cio' che sta sotto il mirino: un tocco fa l'azione scritta, tenuto apre la lista delle altre |
| Davanti a un corpo o a una cassa | Compare l'elenco del contenuto: rotella per scorrere, E prende l'oggetto, R prende tutto tranne cio' che e' indossato, E tenuto apre le altre azioni. Se e' un furto l'elenco e' rosso: E o R tenuti rubano, un tocco di E apre le altre azioni |
| Lista aperta | Rotella o W / S per scorrere, E per confermare; Esc, tasto destro o A / D per annullare |
| Q | Attacca il bersaglio successivo: prima chi ti sta attaccando, poi gli ostili in vista entro 30 metri |
| Tab (tenuto) | Ruota delle azioni: muovi il mouse verso una voce e lascia; la rotella cambia pagina. *Orders*: Heal, Block, Hold, Passive, Jobs, Ranged, Taunt, Sneak. *Companions* (solo se hai compagni di squadra): Follow, Guard, Wait, Go there, Attack, Medic, Carry, Passive; accanto c'e' l'elenco dei compagni con cosa fanno, e Q / E scelgono a chi vanno gli ordini. *Menus*: Inventory, Stats, Map, Tech, Squad, Wiki, Rescue, Medic, Prospect, Speed. Al centro, Esc o tasto destro annullano |
| V | Comanda i compagni su cio' che punti: un nemico, attaccano; una miniera o una macchina, ci lavorano; un cantiere, costruiscono; un alleato a terra, lo raccolgono; un compagno, segue o aspetta; il terreno, ci vanno. Tenuto, tornano tutti a seguirti |
| X | Passa a guidare il prossimo della squadra |
| Alt (tenuto) | Libera il puntatore e fa tornare i pannelli; come nel gioco, evidenzia gli oggetti a terra e i personaggi |
| Shift+G | Interfaccia pulita o completa |
| Tasto destro | Come nel gioco: ordina o cammina verso il punto sotto il mirino |
| Z | Cammina o corri |
| U | Avanza da solo; W o S lo interrompono |
| N | Aggancia la visuale al bersaglio davanti a te, o lo sgancia |
| Shift+X | Spalla destra, sinistra, centro |
| Shift+C | Furtivita' |

I tasti del mod si cambiano nella pagina Controls. Sensibilita', campo visivo, altezza, spalla, collisioni, mirino, scritte, interfaccia pulita, bussola, bersaglio attaccato e distanza di interazione sono nella pagina Mods delle impostazioni.
Tab nel gioco cambia squadra: lo fa ancora con il controllo diretto spento o tenendo Alt, oppure scegliendo un altro tasto per la ruota.
Selezionando un altro personaggio (ritratto o tasti numerici) si passa a controllare lui.

In gioco le scritte del mod sono in inglese, come quelle di Kenshi.

## Limiti

- Il movimento usa gli ordini del gioco: davanti a un ostacolo il personaggio puo' aggirarlo invece di fermarsi.
- Le azioni ostili (attaccare chi non e' ostile, rubare, rapire, stordire) sono in rosso e si confermano tenendo premuto E per mezzo secondo.
- Il loot rapido compare entro 3 metri e mezzo, mai in combattimento o in pausa, e solo su corpi a terra e casse aperte. Spazio, peso, furti e testimoni li decide il gioco. Su un server altrui l'elenco non compare: resta la finestra del gioco.
- Mentre attacchi, in alto compaiono nome e distanza del bersaglio, che ha anche una freccia e un contorno rossi.
- Frecce rosse intorno al mirino indicano chi ti attacca da fuori dallo schermo: in alto davanti, in basso alle spalle, piu' grandi se vicini.
- Con l'interfaccia pulita ora, soldi e velocita' compaiono in basso a destra per qualche secondo quando soldi o velocita' cambiano; reati e taglia restano in basso a sinistra finche' durano.
- La bussola mostra solo i luoghi che la mappa conosce gia': gli 8 piu' vicini entro 5 km, piu' i tuoi avamposti, segnalini e compagni di squadra (in verde, in rosso se a terra). In rosso campi e nidi. Il nome compare quando il luogo e' davanti a te.
- La cura della ruota vale per il ferito non ostile sotto il mirino, altrimenti per te. Serve il kit adatto, e il gioco non cura chi sta combattendo; muoversi la interrompe. Rescue e Medic cercano una volta sola un alleato da soccorrere; per renderli lavori fissi usa Shift e il pulsante del gioco.
- Gli ordini ai compagni valgono per quello sotto il mirino, altrimenti per quello scelto nell'elenco (a qualunque distanza, e la scelta vale anche per V), altrimenti per tutta la squadra entro 200 metri. Finito Attack, Medic o Carry, chi ti seguiva torna a seguirti. Attack accetta solo nemici ostili o il tuo bersaglio. Un compagno svenuto non riceve ordini; se svieni tu, puoi ancora darne.
- Un avviso dice quando un compagno che lavorava resta fermo; si spegne con "Idle companions" nella pagina Mods.
- Chi mina o lavora continua finche' non lo richiami (V tenuto). Quanti possono lavorare insieme a una macchina lo decide il gioco.
- Passando a un compagno che ti seguiva, il personaggio di prima e gli altri seguono lui; chi combatte o lavora continua. V in multiplayer e' anche il tasto per parlare: cambia uno dei due nella pagina Controls.
- La camera reagisce: nello scontro si allontana e si alza, in furtivita' si abbassa, al chiuso si avvicina, di corsa allarga la vista, e un colpo subito la scuote. La rotella ha la precedenza finche' la situazione non cambia; ogni effetto si spegne nella pagina Mods.
- La barra di tenuta dice quanto manca prima che un personaggio cada: segue la parte vitale (testa, petto, addome) o il sangue piu' vicini alla soglia di svenimento, non la media delle ferite. La sagoma accanto, quando e' ferito, mostra dove.
- Muoversi annulla l'ordine in corso, anche un attacco. Dopo aver premuto E bisogna lasciare e ripremere i tasti di movimento per riprendere il controllo. Il combattimento resta quello automatico di Kenshi.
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

Le immagini della ruota (`mod/wheel.png`) le disegna `art/wheel.py`, che richiede Python con Pillow.

## Licenza

GPL-3.0-or-later, come MeitouClient. Vedi [LICENSE](LICENSE).
