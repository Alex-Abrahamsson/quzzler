# Quzzler

Quzzler is a quiz game for a TV screen, with players using their phones as controllers.

The repository contains both applications:

- `app/` — Next.js frontend
- `backend/Quzzler.Api/` — ASP.NET Core Web API

## Run locally

Start the frontend from the repository root:

```bash
npm install
cp .env.example .env.local
# Set the Firebase web config in .env.local
npm run dev
```

Start the API in a separate terminal:

```bash
cd backend/Quzzler.Api
dotnet run
```

The API health endpoint is available at `/health`. Build the backend solution with:

```bash
dotnet build backend/Quzzler.sln
```

Run the round-rule tests with `dotnet test backend/Quzzler.sln`.

The local API test endpoint is `/api/test`.

For automatic, independently filtered deployments from `master` to two Azure
App Services, see [Deployment to Azure](docs/deployment.md). The setup script
configures Azure resources, GitHub OIDC, Firebase settings and public build variables.

The API removes rooms older than `RoomCleanup:MaxAgeHours` (default 6) every
`RoomCleanup:IntervalMinutes` (default 30), with an immediate cleanup at startup.
On Azure Free F1, cleanup pauses while the API is asleep and resumes on startup.
On Basic or higher, **Always On** keeps background cleanup running.

Quiz questions live in the Firestore `questions` collection
(`category`, `text`, `options` (4), `correctIndex`). If the collection is empty
on startup, the API seeds it from `backend/Quzzler.Api/Data/questions.seed.json`.
Each game picks `Rooms:QuestionsPerGame` (default 10) random questions.
Jeopardy has its own Firestore `jeopardyQuestions` collection, seeded from
`backend/Quzzler.Api/Data/jeopardyQuestions.seed.json` when empty. Jeopardy
documents use `text` for the clue, `answer` for the canonical answer, and
optional `acceptedAnswers` for aliases such as first or last names. Matching
ignores case, spaces and punctuation and tolerates one character typo for
answers of at least four characters.
The API also needs `Firebase__ProjectId`.

## Game modes

The TV lobby offers ordinary quiz, Fastest First, Point Thief, Double or Nothing,
Final, or a mixed match in that order. `Rooms:QuestionsPerGame` is the total
number of main questions. A mixed match with at least five questions reserves
one for Final and splits the rest between the four preceding rounds.
Shorter mixed matches use the first two, three or four round types; with only
one question they use Fastest First. Bonus questions are extra and distinct.
Scores carry over, with a six-second rules introduction before each round.

Ordinary quiz retains its time-based 500–1000 points for a correct answer.
Fastest First awards 1000 to the earliest correct answer and 500 to other
correct answers; wrong or missing answers earn zero. The API timestamps
answers on receipt, not the phones. Correct answers received in the same
millisecond share the first-place award. Scoring happens at reveal and does
not expose correctness before the question ends.

`POST /api/rooms/{code}/start` accepts `hostKey` and optional `mode`
(`Standard`, `FastestFirst`, `PointThief`, `DoubleOrNothing`, `Final`, `Mixed`;
defaults to `Standard` for older clients). Optional `gameType` is `Quiz` or
`Jeopardy`; it defaults to `Quiz`.
Room state now includes `RoundIntro`, `rounds`, `roundIndex` and `introEndsAt`.
The TV requests advance after the introduction; the server checks its deadline.
Restart clears the round plan while keeping the room and players.
`POST /api/rooms/{code}/end` accepts `hostKey` and ends an active game,
returning the existing room and players to the lobby.
Advance requests from the TV include `expectedState` and `expectedVersion`
(question `startedAt`, betting `startedAt`, or `introEndsAt` during an introduction) to reject
duplicate or outdated transitions.

## Jeopardy

Choose **Jeopardy** when starting a room to play a separate server-managed
game. The board has six categories and five questions worth 100–500 points.
Categories and clues are drawn only from the separate Firestore
`jeopardyQuestions` collection. Each of six categories must have at least five
unique questions; the API rejects the start if the bank cannot fill the board.
The first chooser is selected randomly, then the last player to
answer correctly chooses the next cell. The clue appears on the TV for five
seconds, followed by a 15-second phone buzzer window. The first buzz gets
20 seconds to answer. Wrong answers lose the cell value and let players who
have not buzzed try; unanswered timeouts do not deduct points. The TV reveals
the result for six seconds before returning to the board.

Point Thief keeps ordinary answer points. After the reveal, the earliest
correct player gets a wheel containing every opponent. Ties for the earliest
correct answer are broken randomly on the server. Nobody correct, or only one
player, skips the wheel. The winner presses **Stop** on their phone; the API
randomly chooses the opponent and publishes a synchronized 4–6 second braking
animation. Stop timing does not let the player choose an opponent. If nobody
presses Stop within 15 seconds, the TV requests an automatic server stop.
When braking ends, one atomic RTDB update transfers up to 500 points (capped
at the opponent's score) and shows the result for five seconds.

Wheel states are `WheelSpinning`, `WheelStopping`, and `WheelResult`.
`POST /api/rooms/{code}/wheel/stop` requires `playerId`, `playerKey`, and
`wheelStartedAt`. Join now returns a private `playerKey`, stored only on the
phone and in `roomSecrets`; public player IDs alone cannot stop the wheel.
Old phone sessions without this key can still answer but need a new room/join
to use Stop (the automatic stop prevents a stalled game). Reloading the TV
resumes the wheel from server timestamps; restart clears it but keeps player keys.

Double or Nothing keeps ordinary scoring. After reveal, the earliest correct
player gets 15 seconds to accept a private opportunity or keep their gain.
Ties are broken randomly. Accepting shows a distinct bonus question on the TV;
only that player can answer. A correct bonus adds the previous question's gain
again; wrong or missing answers remove that gain, never earlier points.
No choice in time keeps the gain. No correct answer skips the offer.
Startup reserves the extra questions and explicitly rejects an insufficient bank.

Final displays only the category during a 15-second betting phase. Players
commit once, from zero to their current balance, with wagers kept in
`roomSecrets`. Missing bets count as zero. The question is published only once
everyone has bet or betting expires. Correct answers add the stake (equivalent
to returning double); wrong or missing answers subtract it. Wagers and signed
score changes are revealed together. Standalone Final has one question and
starts everyone at 1000 points; mixed Final uses existing scores.

New states: `Betting`, `BonusOffer`, `BonusPlaying`, `BonusReveal`.
`POST /api/rooms/{code}/bet` takes `playerId`, `playerKey`, `amount`,
`bettingStartedAt`; `/bonus/choice` takes `playerId`, `playerKey`, `accept`,
`offerStartedAt`. Bonus and Final answers also require `playerKey`.
The Firestore category is carried with the question; missing categories use
`Allmänt`. Restart clears wagers, offers and reserved bonus questions.

## Additional modes and question formats

The lobby also offers **Elimination**, **Sort**, **Number**, **Image** and
**Audio** as standalone modes. The existing mixed match keeps its five-round
plan. All scoring, validation and elimination remain on the API.

Elimination requires two players and starts each at two lives. Wrong or missing
answers cost one life; eliminated players cannot answer and do not delay the
round. The last survivor gets 1000 bonus points. If the configured question
limit is reached, remaining players share the round win (1000 each). Losing the
last life simultaneously restores only those tied players to one life for a
sudden-death question. Extra unused questions are drawn if needed; if the bank
is exhausted, remaining tied players share the win. Restart clears life state.

Firestore question `kind` defaults to `Choice` for existing documents:

| Kind | Additional fields | Answer/scoring |
| --- | --- | --- |
| `Sort` | four `options`, `correctOrder` (permutation of indexes 0–3) | exact order: 500–1000 time-based points |
| `Number` | `correctNumber` (finite, within ±1e12) | closest guess: 1000; equal distances share first |
| `Image` | four `options`, `correctIndex`, `mediaUrl` | normal choice scoring |
| `Audio` | four `options`, `correctIndex`, `mediaUrl` | normal choice scoring |

TV shows sort options and media; phones show only symbol controls or a numeric
input, never question text. Media URLs are local `/media/…` paths, served by
the Next.js frontend. Audio tries autoplay and provides controls plus an
explicit prompt if the browser blocks playback.

`questions.formats.seed.json` adds 12 starter questions (three per format) with
stable Firestore IDs even in an existing question bank. Missing IDs are added
on startup; existing documents are never overwritten. The generated SVG shapes
and synthesized beep WAV clips in `public/media/` are original demo material.
Each game draws only the selected format and uses the available question count.

`/answer` now additionally accepts `order` or `number` and
`questionStartedAt`. These must match the current question format and version.
New modes require the private `playerKey`. Correct orders/numbers and submitted
numeric guesses are published only at reveal. Public room state includes
`lives`, `suddenDeath`, and `eliminationWinners`.

Run a **single API instance**: room mutations are serialized in-process.
Horizontal scaling requires distributed concurrency control for the RTDB
read/modify/write operations before adding more instances.
