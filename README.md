# Dictée Valley

A [SMAPI](https://smapi.io) mod for Stardew Valley 1.6 that turns spelling and verb practice into part of the
game. At the start of every in-game day the player answers a short quiz (10 correct answers by default) before
play continues, and Pierre offers an optional mission in his shop with gold and gifts as a reward.

The words and verbs come from a plain text file you write each week. French is built in, Spanish is included,
and other languages can be added with one file.

- [English instructions](#english)
- [Instrucciones en español](#español)
- [For developers](#for-developers)

---

## English

### Install

1. Install Stardew Valley 1.6 and [SMAPI](https://smapi.io) 4.x.
2. Unzip the mod so that you have `Stardew Valley/Mods/DicteeValley/`.
3. Start the game through SMAPI. The SMAPI window prints a summary of the word list it found.

In multiplayer, each player who wants the quiz installs the mod on their own computer.

### What the player sees

- **Daily quiz.** Each in-game morning a quiz opens and cannot be closed until it is finished. There are three
  kinds of question: conjugate a verb, give a plural, and look at a word then write it from memory.
- **Mistakes.** Accents count. A miss shows the correct answer, which must be copied out, and the question comes
  back a little later. Feedback says what was wrong: accents only, the article, or the word itself.
- **Rewards.** Gold for finishing, a bonus for no mistakes, and a streak counter.
- **Pierre's missions.** Walking into Pierre's shop, he offers one short mission per in-game day: 5 correct
  answers for gold, a random gift, a bonus gift for a perfect run and friendship with Pierre.
- **Accent buttons** under the answer box, for keyboards without accented keys.

### Choosing the language

Open `Mods/DicteeValley/config.json` (created the first time the game runs) and set:

```json
"Language": "fr"
```

| Value | Language | Word files go in |
| --- | --- | --- |
| `"fr"` | French (default) | `Mods/DicteeValley/words/` |
| `"es"` | Spanish | `Mods/DicteeValley/words/es/` |

Restart the game after changing the language. All on-screen text, Pierre's lines and the accent buttons follow
the language.

### Updating the word and verb list

Each week, put **one plain text file** in the words folder for your language, named after the Monday of the
week: `2026-11-30.txt`. Save it as UTF-8 (the default in most editors). No restart is needed: the folder is
read again at the start of every quiz.

The newest file that is not dated in the future is "this week". Older files are kept for review questions, so
leave them in the folder.

**French file** (`words/2026-11-30.txt`):

```
# lines starting with # are ignored
dictée: 2026-12-04

mots:
un animateur, local/locaux, un genou/des genoux, dangereuse.

palier 3:
un spectateur, collectif

verbes imparfait:
aller, avoir, être et faire
```

**Spanish file** (`words/es/2026-11-30.txt`):

```
# las líneas que empiezan por # se ignoran
dictado: 4 de diciembre de 2026

palabras:
el lápiz/los lápices, la canción/las canciones, también, el pingüino.

nivel 3:
difícil, el murciélago

verbos imperfecto:
ser, ir, tener, hablar y comer
```

Rules, for every language:

- Every section is optional. A file with no section names at all is just a list of words.
- Separate items with commas or new lines. You can paste the teacher's sentence as it is.
- `singular/plural` (for example `un genou/des genoux`) also creates a "write the plural" question.
- Keep the article if the child must learn it (`un genou`, `el lápiz`).
- A verb section names its tense: `verbes imparfait:`, `verbos pretérito:`. With no tense, the present is used.
- Section names are not case- or accent-sensitive.

| | French | Spanish |
| --- | --- | --- |
| Words | `mots:` | `palabras:` |
| Harder words | `palier 3:` | `nivel 3:` |
| Verbs | `verbes <temps>:` | `verbos <tiempo>:` |
| Dictation date | `dictée:` | `dictado:` |
| Tenses included | présent, imparfait, futur simple | presente, imperfecto, pretérito, futuro |

**Check a new file without playing:** type `dictee_check` in the SMAPI window. It prints the file used, how
many words and verbs it found, and every line it could not understand.

### Adding a verb or a tense

Conjugations are not generated; they are looked up in a hand-checked file, so only the listed verbs can be
quizzed:

- French: `Mods/DicteeValley/assets/conjugations.json`
- Spanish: `Mods/DicteeValley/assets/conjugations.es.json`

Add an entry with the six forms in order (I, you, he/she, we, you plural, they), **without the pronoun**:

```json
"chanter": {
  "présent":   ["chante", "chantes", "chante", "chantons", "chantez", "chantent"],
  "imparfait": ["chantais", "chantais", "chantait", "chantions", "chantiez", "chantaient"]
}
```

Restart the game afterwards. If a word file names a verb or tense that is missing, the mod skips those
questions and says so in the SMAPI window (`dictee_check` lists them).

### Settings (`config.json`)

| Setting | Default | Meaning |
| --- | --- | --- |
| `Enabled` | `true` | Master switch. |
| `Language` | `"fr"` | Language to practise. |
| `GateMode` | `"InGameDay"` | `InGameDay` = every in-game morning, `RealDay` = once per real day, `Off` = never. |
| `QuestionsPerSession` | `10` | Correct answers needed for the daily quiz. |
| `Tiers` | `[2, 3]` | Use `[2]` to skip the "palier 3 / nivel 3" words. |
| `EnableConjugation`, `EnablePlural`, `EnableLookCoverWrite` | `true` | Turn question types on or off. |
| `ShowSeconds` | `4` | How long a word is shown before it is hidden. |
| `ReviewShare` | `0.2` | Share of questions taken from older weeks. |
| `RewardGold`, `PerfectBonusGold` | `250`, `250` | Gold for the daily quiz. |
| `EnableMissions`, `MissionsPerDay`, `MissionQuestions` | `true`, `1`, `5` | Pierre's missions. |
| `MissionGold`, `MissionFriendship`, `MissionItems`, `MissionPerfectItems` | | Mission rewards. |
| `EnableInMultiplayer` | `true` | Run the quiz in co-op. The game clock cannot pause there. |
| `ParentBypassKey` | `LeftControl + LeftShift + F9` | Closes the quiz without credit. |
| `AccentButtons` | `""` | Your own accent buttons; empty uses the language's. |

### For the parent or teacher

- **Skip a quiz:** press Ctrl + Shift + F9, or type `dictee_bypass` in the SMAPI window. It is logged.
- **See what was hard:** `Mods/DicteeValley/progress.log` lists every session, what was asked and each miss.
- **Commands** (typed in the SMAPI window): `dictee_check`, `dictee_start`, `dictee_mission`, `dictee_bypass`,
  `dictee_reset`.

### Adding another language

Copy `Mods/DicteeValley/languages/es.json` to `languages/<code>.json` and translate it: the section names for
the word file, the pronouns, tenses, articles, accent buttons and all on-screen text. Add
`assets/conjugations.<code>.json`, put word files in `words/<code>/`, and set `"Language": "<code>"`. Anything
the file leaves out falls back to French, and the SMAPI window lists what is missing.

In a language file, set `"Enabled": false` on a person to stop asking it (for example *vosotros*).

---

## Español

### Instalación

1. Instala Stardew Valley 1.6 y [SMAPI](https://smapi.io) 4.x.
2. Descomprime el mod de forma que exista `Stardew Valley/Mods/DicteeValley/`.
3. Abre `Mods/DicteeValley/config.json` (se crea la primera vez que arranca el juego) y cambia el idioma:

   ```json
   "Language": "es"
   ```

4. Vuelve a abrir el juego con SMAPI. La ventana de SMAPI muestra un resumen de la lista de palabras.

En multijugador, cada jugador que quiera el dictado instala el mod en su propio ordenador.

### Qué ve el jugador

- **Dictado diario.** Cada mañana del juego se abre un cuestionario que no se puede cerrar hasta terminarlo
  (10 respuestas correctas). Hay tres tipos de pregunta: conjugar un verbo, escribir un plural y mirar una
  palabra para escribirla después de memoria.
- **Errores.** Las tildes cuentan. Si hay un fallo, se muestra la respuesta correcta, hay que copiarla y la
  pregunta vuelve un poco más tarde. El mensaje indica qué falló: las tildes, el artículo o la palabra.
- **Recompensas.** Oro al terminar, una bonificación si no hay faltas y un contador de días seguidos.
- **Misiones de Pierre.** Al entrar en la tienda de Pierre, ofrece una misión corta al día: 5 respuestas
  correctas a cambio de oro, un regalo, un regalo extra si no hay faltas y amistad con Pierre.
- **Botones de tildes** (á é í ó ú ü ñ ¿ ¡) debajo de la casilla, para teclados sin esas teclas.

### Cómo actualizar la lista de palabras y verbos

Cada semana, guarda **un solo archivo de texto** en `Mods/DicteeValley/words/es/`, con el nombre del lunes de
esa semana: `2026-11-30.txt`. Guárdalo en UTF-8 (lo habitual en la mayoría de editores). No hace falta
reiniciar el juego: la carpeta se vuelve a leer al empezar cada dictado.

El archivo más reciente que no tenga fecha futura es "esta semana". Los anteriores sirven para las preguntas
de repaso, así que déjalos en la carpeta.

```
# las líneas que empiezan por # se ignoran
dictado: 4 de diciembre de 2026

palabras:
el lápiz/los lápices, la canción/las canciones, también, el pingüino.

nivel 3:
difícil, el murciélago

verbos imperfecto:
ser, ir, tener, hablar y comer
```

Reglas:

- Todas las secciones son opcionales. Un archivo sin ningún título es simplemente una lista de palabras.
- Separa las palabras con comas o saltos de línea. Puedes pegar la frase del profesor tal cual.
- `singular/plural` (por ejemplo `el lápiz/los lápices`) crea además una pregunta de "escribe el plural".
- Escribe el artículo si hay que aprenderlo (`el lápiz`, `la canción`).
- La sección de verbos indica el tiempo: `verbos presente:`, `verbos imperfecto:`, `verbos pretérito:`,
  `verbos futuro:`. Si no se indica, se usa el presente.
- Los títulos de sección no distinguen mayúsculas ni tildes.

**Para comprobar un archivo nuevo sin jugar:** escribe `dictee_check` en la ventana de SMAPI. Muestra el
archivo usado, cuántas palabras y verbos ha encontrado y cada línea que no ha entendido.

### Cómo añadir un verbo o un tiempo

Las conjugaciones no se generan: se consultan en un archivo revisado a mano,
`Mods/DicteeValley/assets/conjugations.es.json`, así que solo se pueden preguntar los verbos que están ahí.
Incluye 15 verbos (ser, estar, tener, hacer, ir, poder, decir, ver, dar, saber, querer, venir, hablar, comer,
vivir) en presente, imperfecto, pretérito y futuro.

Añade una entrada con las seis formas en orden (yo, tú, él/ella/usted, nosotros, vosotros, ellos/ellas/ustedes),
**sin el pronombre**:

```json
"cantar": {
  "presente":   ["canto", "cantas", "canta", "cantamos", "cantáis", "cantan"],
  "imperfecto": ["cantaba", "cantabas", "cantaba", "cantábamos", "cantabais", "cantaban"]
}
```

Reinicia el juego después. Si un archivo de palabras nombra un verbo o un tiempo que falta, el mod se salta
esas preguntas y lo avisa en la ventana de SMAPI (`dictee_check` los enumera).

**Sin "vosotros":** en `Mods/DicteeValley/languages/es.json`, dentro de `"Persons"`, pon `"Enabled": false`
en la entrada de `vosotros` y reinicia el juego.

### Para madres, padres y docentes

- **Saltarse un dictado:** pulsa Ctrl + Mayús + F9, o escribe `dictee_bypass` en la ventana de SMAPI. Queda
  registrado.
- **Ver qué ha costado más:** `Mods/DicteeValley/progress.log` recoge cada sesión, lo que se preguntó y cada
  fallo.
- **Ajustes:** la tabla de `config.json` de la sección en inglés describe cada opción (preguntas por sesión,
  recompensas, frecuencia del dictado, misiones de Pierre).

---

## For developers

| Path | What |
| --- | --- |
| `src/DicteeValley.Core/` | Pure quiz logic (parser, language packs, generators, grader, Leitner scheduler, session, gate rules). No game references. |
| `src/DicteeValley/` | The SMAPI mod: `ModEntry`, `PracticeController` (gate, missions, rewards), `PracticeMenu`, config. |
| `src/DicteeValley/words/`, `languages/`, `assets/` | Seed word files, language files and conjugation data, deployed with the mod. |
| `src/DicteeValley.Web/` | The same core in the browser (Blazor WebAssembly), live at https://dictee.dyob.ca. `./deploy.sh` publishes it to LXC 104 on pve1 (home cluster). |
| `tests/DicteeValley.Core.Tests/` | xUnit tests for the core, including the shipped French and Spanish data. |
| `tools/TestHarness/`, `tools/ingame_check.py` | Dev-only in-game checks (never leave the harness installed for play). |
| `spikes/` | The original risk-spike mod and its results. |

Needs the .NET SDK (6 or later), Stardew Valley 1.6 and SMAPI 4.x.

```bash
dotnet test                      # unit tests
dotnet build src/DicteeValley    # builds, copies the mod into <game>/Mods/DicteeValley and makes a release zip in bin/
```

Close the game before building: the build overwrites the installed mod files.

Progress (gate, streak, Leitner boxes) is stored in SMAPI global data, per computer and shared by all saves.

### Web version

`src/DicteeValley.Web` runs `DicteeValley.Core` unchanged in the browser: the word files in `src/DicteeValley/words/` and
`assets/conjugations.json` are compiled in, written to the WebAssembly in-memory file system and read by the same
`TextFileWordListSource`. Progress, settings and the session log live in the browser's localStorage. Parents can paste
a week's list at `/parents` (same file format, it overrides the built-in file of that week on that device only) and
"Vérifier" prints the `dictee_check` summary. To publish a new week for every device, add the `.txt` file to
`src/DicteeValley/words/` and run `src/DicteeValley.Web/deploy.sh`. Keep `InvariantGlobalization` off: accent folding
needs ICU.

## Licence

MIT — see [LICENSE](LICENSE). Stardew Valley is © ConcernedApe; this repository contains no game code or assets.
