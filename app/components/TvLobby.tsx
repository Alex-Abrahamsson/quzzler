"use client";

import { useEffect, useState } from "react";
import { QRCodeSVG } from "qrcode.react";
import {
  ApiError,
  advanceRoom,
  createRoom,
  restartRoom,
  startRoom,
} from "../lib/api";
import { hostSession, type HostSession } from "../lib/session";
import { useRoom, type Room } from "../lib/useRoom";
import AnswerOptions from "./AnswerOptions";
import TimerBar from "./TimerBar";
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
  const [ready, setReady] = useState(false);
  const [session, setSession] = useState<HostSession | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let active = true;

    void Promise.resolve().then(() => {
      if (active) {
        setSession(hostSession.load());
        setReady(true);
      }
    });

    return () => {
      active = false;
    };
  }, []);

  async function handleCreate() {
    setBusy(true);
    setError("");
    try {
      const created = await createRoom();
      hostSession.save(created);
      setSession(created);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Något gick fel.");
    } finally {
      setBusy(false);
    }
  }

  function handleReset() {
    hostSession.clear();
    setSession(null);
  }

  if (!ready) {
    return null;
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

  return (
    <Lobby
      code={session.code}
      hostKey={session.hostKey}
      onReset={handleReset}
    />
  );
}

function Lobby({
  code,
  hostKey,
  onReset,
}: {
  code: string;
  hostKey: string;
  onReset: () => void;
}) {
  const room = useRoom(code);
  const players = room?.players ?? [];
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [retry, setRetry] = useState(0);

  async function handleRestart() {
    setBusy(true);
    setError("");
    try {
      await restartRoom(code, hostKey);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Något gick fel.");
    } finally {
      setBusy(false);
    }
  }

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
      // The server decides; if it is not ready yet (e.g. clock skew), try again.
      advanceRoom(code, hostKey).catch(() =>
        setTimeout(() => setRetry((r) => r + 1), 1000),
      );
    }, delay);

    return () => clearTimeout(timer);
  }, [state, questionIndex, endsAt, everyoneAnswered, code, hostKey, retry]);

  if (room === null) {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Rummet finns inte längre</h1>
        <button className={styles.button} onClick={onReset}>
          Skapa nytt rum
        </button>
      </main>
    );
  }

  if (room?.state === "Playing" && room.currentQuestion) {
    return (
      <main className={styles.screen}>
        <p className={styles.hint}>
          Fråga {room.currentQuestion.index + 1} av {room.questionCount}
        </p>
        <h1 className={styles.question}>{room.currentQuestion.text}</h1>
        <TimerBar
          endsAt={room.currentQuestion.endsAt}
          startedAt={room.currentQuestion.startedAt}
        />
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
        <div className={styles.actions}>
          <button className={styles.button} disabled={busy} onClick={handleRestart}>
            {busy ? "Startar om..." : "Spela igen"}
          </button>
          <button className={styles.secondaryButton} onClick={onReset}>
            Nytt rum
          </button>
        </div>
        {error && <p className={styles.error}>{error}</p>}
      </main>
    );
  }

  const joinUrl = `${process.env.NEXT_PUBLIC_SITE_URL || window.location.origin}/join?code=${code}`;

  return (
    <main className={styles.screen}>
      <div className={styles.joinInfo}>
        <div className={styles.qr}>
          <QRCodeSVG size={220} value={joinUrl} />
        </div>
        <div>
          <p className={styles.hint}>Skanna eller ange rumskod</p>
          <p className={styles.code}>{code}</p>
        </div>
      </div>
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
