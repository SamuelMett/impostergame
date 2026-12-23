# Spoofed

A live end-of-class review game for AP Cybersecurity.

Everyone answers the same review question, except one secret **Spoofer** who gets a different question built so their answer could pass for a real one. Answers go up on the board, the class talks it over while the Spoofer bluffs, and everyone votes.

| Everyone gets | The Spoofer gets |
| --- | --- |
| What port does DNS use by default? | Pick a number between 1 and 100. |
| How many bits long is an IPv4 address? | Pick a number between 8 and 128. |
| Is 192.168.1.10 a public or a private IP address? | Would you want your diary to be public or private? |

If the Spoofer answers 53, nobody can tell. If they answer 87, the class has questions.

## How a game runs

1. The teacher opens **/host**, picks a topic and creates a game. A 4-letter join code shows on the board.
2. Students open **/play** on their laptops and enter the code and their name.
3. Each round:
   - **Answer:** every student sees a question on their own screen and types a short answer. One of them has the Spoofer question.
   - **Reveal:** the board shows the real question and every answer. The Spoofer finds out their role here (or earlier, if the teacher turned that on).
   - **Discuss and vote:** students vote on their screens for who they think the Spoofer is.
   - **Results:** the board shows who it was, both questions, the correct answer with a short explanation, the vote tally and the scores.
4. After the last round the board shows final scores.

### Scoring

- **+100** to each player who votes for the Spoofer.
- **+200** to the Spoofer if they get away.
- The Spoofer is caught only with **strictly the most votes**. A tie for first means they get away.
- If the Spoofer leaves or is removed mid-round, that round doesn't count.

Everyone plays the Spoofer once before anyone plays it twice, and nobody gets it two rounds in a row.

## Tech stack

| Part | What |
| --- | --- |
| Back end | ASP.NET Core 10 (C#), SignalR for live rooms, minimal API endpoints |
| Front end | React 19 + TypeScript, Vite, React Router, `@microsoft/signalr` |
| Tests | xUnit (game rules, question sets, full rounds over real SignalR connections), Vitest (front-end helpers) |
| CI | GitHub Actions (`.github/workflows/server.yml` and `client.yml`) runs both test suites and the production build on every push and pull request to `dev`, `stage` and `main` |

```
impostergame/
├── server/
│   ├── Spoofed.Server/          ASP.NET Core app
│   │   ├── Game/                Rules (GameRoom), join codes, in-memory store, view models
│   │   ├── Hubs/GameHub.cs      SignalR hub: create, join, rounds, votes, reconnects
│   │   ├── Questions/           Question set model and JSON loader
│   │   ├── QuestionSets/        One JSON file per topic (3.1 ships with the app)
│   │   └── Program.cs           Startup, /api endpoints, static files
│   └── Spoofed.Server.Tests/    xUnit tests
├── client/                      React + TypeScript app
│   └── src/
│       ├── api/                 SignalR hook, types, saved sessions
│       ├── pages/               Home, Host (teacher), Play (student)
│       ├── components/          Shared UI pieces
│       └── lib/                 Helpers and the game's display names (terms.ts)
└── Spoofed.sln
```

## Run it locally

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js 22](https://nodejs.org/).

### Development (two terminals, hot reload)

```bash
# Terminal 1: back end on http://localhost:5080
cd server/Spoofed.Server
dotnet run
```

```bash
# Terminal 2: front end on http://localhost:5173
cd client
npm install
npm run dev
```

Open http://localhost:5173/host for the teacher screen and http://localhost:5173/play in other browser windows (or private windows) for students. The front end forwards `/api` and `/hubs` calls to the back end.

### Classroom (one process)

```bash
cd client
npm install
npm run build              # writes the front end into server/Spoofed.Server/wwwroot

cd ../server/Spoofed.Server
dotnet run                 # serves everything on port 5080, on all network interfaces
```

Open http://localhost:5080/host on the teacher laptop. The lobby screen shows the address students should type, using the laptop's network address (for example `http://192.168.1.20:5080/play`).

Students' laptops must be on the same network as the teacher laptop, and the school network has to allow connections to port 5080. If students can't connect, check the laptop's firewall and ask IT whether device-to-device traffic is allowed on the student Wi-Fi.

### Tests

```bash
dotnet test                # from the repo root: back-end tests
cd client && npm test      # front-end tests
```

## Branches and releases

| Branch | What it's for |
| --- | --- |
| `feature/*`, `fix/*`, `docs/*` | One branch per piece of work. Open a pull request into `dev`. |
| `dev` | Everything that's finished and passing tests. Try new work here. |
| `stage` | A release candidate. Promote `dev` → `stage` with a pull request and test it in a real class run. |
| `main` | What's deployed and used with students. Only `stage` → `main` pull requests land here. |

Nobody commits straight to `dev`, `stage` or `main`. CI must pass before merging. Turning on branch protection for those three branches in GitHub (Settings → Branches) enforces this.

## Adding or editing topics

Each topic is one JSON file in `server/Spoofed.Server/QuestionSets/`. The server reads the folder every time the host screen loads topics, so a new or edited file shows up without a restart (in development, edit the file in that folder; in a published build, edit the copy next to the app).

```json
{
  "id": "3.2",
  "title": "3.2 Your Topic Title",
  "unit": "Unit 3: Networking and Network Security",
  "description": "One line shown on the host screen.",
  "pairs": [
    {
      "question": "What port does HTTPS use by default?",
      "spooferQuestion": "Pick a number between 20 and 500.",
      "answer": "443",
      "explanation": "HTTPS is HTTP over TLS, and it listens on port 443."
    }
  ]
}
```

- `id`, `title`, and at least one pair with `question` and `spooferQuestion` are required. `answer` and `explanation` are optional but show up on the results screen, so they're worth filling in.
- Ids must be unique. A file with a problem is skipped and the reason is written to the server log, so one typo doesn't break the other topics.
- Good pairs make the Spoofer's honest answer look like a plausible answer to the real question: number ranges for numeric answers, "name something…" prompts for terms, "public or private?" style choices for yes/no facts.

## Design choices

- **No database.** A game lasts one class period, so live games are kept in memory and cleaned up after 4 idle hours. Restarting the server ends games in progress. Question sets are files so they're easy to edit and version in Git. If saved history or teacher accounts are added later, Entity Framework with Azure SQL would slot in behind `QuestionSetRepository` and a new results store.
- **The board never gives the Spoofer away.** The host screen is projected, so it shows no question while students answer and only shows the Spoofer's name on the results screen.
- **Each student gets their own view.** The server sends every player a personalized snapshot, so only the Spoofer's device ever receives the Spoofer question.
- **Reconnects.** A refresh or Wi-Fi drop puts students back in their seat (their session is saved in the browser). The teacher's game survives a refresh of the host tab too.
- **Join codes** are 4 letters with no vowels, so they can't spell words, and no I, O or Y, so they're easy to read from the back of the room.
- **Teacher controls.** The teacher can remove a player (for an inappropriate name, say), reveal answers before everyone finishes, and end the game early.
- **Renaming.** All the player-facing names (game name, "Spoofer", "Legit") live in `client/src/lib/terms.ts`. Server error messages use "Spoofer" in a few places in `server/Spoofed.Server/Game/`.

## Ideas for later

- More topics for Unit 3 (3.2 to 3.16).
- An optional answer timer.
- A host screen for writing or pasting question pairs without editing files.
- Hosting it on a school server or Azure so students can join without being on the same network.
