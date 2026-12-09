"use client";

import { useEffect, useState } from "react";
import { ApiError, advanceRoom, createRoom, startRoom } from "../lib/api";
import { useRoom, type Room } from "../lib/useRoom";
import AnswerOptions from "./AnswerOptions";
import styles from "./TvLobby.module.scss";

const REVEAL_MS = 6000;

function Scoreboard({
  room,
  showGained = false,
}: {
  room: Room;
  showGained?: boolean;
}) {
  const ranked = [...room.players].sort(
    (a, b) => (room.scores[b.id] ?? 0) - (room.scores[a.id] ?? 0),
  );

  return (
    <ol className={styles.scoreboard}>
      {ranked.map((player) => (
        <li key={player.id}>
          <span>{player.name}</span>
          <span>
            {showGained && (room.reveal?.gained[player.id] ?? 0) > 0 && (
              <em>+{room.reveal?.gained[player.id]} </em>
            )}
            {room.scores[player.id] ?? 0}
          </span>
        </li>
      ))}
    </ol>
  );
}

export default function TvLobby() {
  const [session, setSession] = useState<{
    code: string;
    hostKey: string;
  } | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  async function handleCreate() {
    setBusy(true);
    setError("");
    try {
      setSession(await createRoom());
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Något gick fel.");
    } finally {
      setBusy(false);
    }
  }

  if (!session) {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Quzzler</h1>
        <button className={styles.button} disabled={busy} onClick={handleCreate}>
          {busy ? "Skapar rum..." : "Skapa rum"}
        </button>
        {error && <p className={styles.error}>{error}</p>}
      </main>
    );
  }

  return <Lobby code={session.code} hostKey={session.hostKey} />;
}

function Lobby({ code, hostKey }: { code: string; hostKey: string }) {
  const room = useRoom(code);
  const players = room?.players ?? [];
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  async function handleStart() {
    setBusy(true);
    setError("");
    try {
      await startRoom(code, hostKey);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Något gick fel.");
    } finally {
      setBusy(false);
    }
  }

  const answeredCount = Object.keys(room?.answered ?? {}).length;
  const state = room?.state;
  const questionIndex = room?.currentQuestion?.index;
  const endsAt = room?.currentQuestion?.endsAt;
  const everyoneAnswered = players.length > 0 && answeredCount >= players.length;

  useEffect(() => {
    let delay: number;
    if (state === "Playing" && endsAt !== undefined) {
      delay = everyoneAnswered ? 1000 : Math.max(0, endsAt - Date.now()) + 300;
    } else if (state === "Reveal") {
      delay = REVEAL_MS;
    } else {
      return;
    }

    const timer = setTimeout(() => {
      advanceRoom(code, hostKey).catch(() => undefined);
    }, delay);

    return () => clearTimeout(timer);
  }, [state, questionIndex, endsAt, everyoneAnswered, code, hostKey]);

  if (room?.state === "Playing" && room.currentQuestion) {
    return (
      <main className={styles.screen}>
        <p className={styles.hint}>Fråga {room.currentQuestion.index + 1}</p>
        <h1 className={styles.question}>{room.currentQuestion.text}</h1>
        <AnswerOptions large options={room.currentQuestion.options} />
        <p className={styles.hint}>
          {answeredCount} av {players.length} har svarat
        </p>
      </main>
    );
  }

  if (room?.state === "Reveal" && room.currentQuestion && room.reveal) {
    return (
      <main className={styles.screen}>
        <h1 className={styles.question}>{room.currentQuestion.text}</h1>
        <AnswerOptions
          correct={room.reveal.correctIndex}
          large
          options={room.currentQuestion.options}
        />
        <Scoreboard room={room} showGained />
      </main>
    );
  }

  if (room?.state === "Finished") {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Slutresultat</h1>
        <Scoreboard room={room} />
      </main>
    );
  }

  return (
    <main className={styles.screen}>
      <p className={styles.hint}>Gå till mobilen och ange rumskod</p>
      <p className={styles.code}>{code}</p>
      <h2 className={styles.subtitle}>Spelare ({players.length})</h2>
      <ul className={styles.players}>
        {players.map((player) => (
          <li key={player.id}>{player.name}</li>
        ))}
      </ul>
      {players.length === 0 ? (
        <p className={styles.hint}>Väntar på spelare...</p>
      ) : (
        <button className={styles.button} disabled={busy} onClick={handleStart}>
          {busy ? "Startar..." : "Starta spelet"}
        </button>
      )}
      {error && <p className={styles.error}>{error}</p>}
    </main>
  );
}
