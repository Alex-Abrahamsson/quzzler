"use client";

import { useEffect, useState, type FormEvent } from "react";
import { ApiError, joinRoom, sendAnswer } from "../lib/api";
import { playerSession, type PlayerSession } from "../lib/session";
import { useRoom } from "../lib/useRoom";
import AnswerOptions from "./AnswerOptions";
import TimerBar from "./TimerBar";
import styles from "./JoinForm.module.scss";

export default function JoinForm() {
  const [ready, setReady] = useState(false);
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [joined, setJoined] = useState<PlayerSession | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let active = true;

    void Promise.resolve().then(() => {
      if (!active) {
        return;
      }

      const saved = playerSession.load();
      const linkCode = new URLSearchParams(window.location.search)
        .get("code")
        ?.trim()
        .toUpperCase();

      if (saved && (!linkCode || linkCode === saved.code)) {
        setJoined(saved);
      } else if (linkCode) {
        setCode(linkCode);
      }

      setReady(true);
    });

    return () => {
      active = false;
    };
  }, []);

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError("");
    try {
      const session = await joinRoom(code.trim().toUpperCase(), name.trim());
      playerSession.save(session);
      setJoined(session);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Något gick fel.");
    } finally {
      setBusy(false);
    }
  }

  function handleLeave() {
    playerSession.clear();
    setJoined(null);
  }

  if (!ready) {
    return null;
  }

  if (joined) {
    return (
      <Controller
        code={joined.code}
        onLeave={handleLeave}
        playerId={joined.playerId}
      />
    );
  }

  return (
    <main className={styles.screen}>
      <h1 className={styles.title}>Gå med</h1>
      <form className={styles.form} onSubmit={handleSubmit}>
        <input
          autoCapitalize="characters"
          autoComplete="off"
          className={styles.input}
          maxLength={4}
          onChange={(e) => setCode(e.target.value)}
          placeholder="Rumskod"
          required
          value={code}
        />
        <input
          autoComplete="nickname"
          autoFocus={code.length === 4}
          className={styles.input}
          maxLength={20}
          onChange={(e) => setName(e.target.value)}
          placeholder="Ditt namn"
          required
          value={name}
        />
        <button className={styles.button} disabled={busy} type="submit">
          {busy ? "Ansluter..." : "Gå med"}
        </button>
        {error && <p className={styles.error}>{error}</p>}
      </form>
    </main>
  );
}

function Controller({
  code,
  playerId,
  onLeave,
}: {
  code: string;
  playerId: string;
  onLeave: () => void;
}) {
  const room = useRoom(code);
  const me = room?.players.find((player) => player.id === playerId);
  // Keyed by startedAt so a replay of the same question index starts fresh.
  const [chosen, setChosen] = useState<{
    startedAt: number;
    option: number;
  } | null>(null);
  const [answerError, setAnswerError] = useState("");

  const question = room?.state === "Playing" ? room.currentQuestion : null;
  const submitted = question && chosen?.startedAt === question.startedAt;
  const locked = Boolean(question && (submitted || room?.answered[playerId]));
  const score = room?.scores[playerId] ?? 0;
  const rank = room
    ? 1 + room.players.filter((p) => (room.scores[p.id] ?? 0) > score).length
    : 0;

  async function handleSelect(option: number) {
    if (!question) {
      return;
    }

    setChosen({ startedAt: question.startedAt, option });
    setAnswerError("");
    try {
      await sendAnswer(code, playerId, option);
    } catch (e) {
      setAnswerError(e instanceof ApiError ? e.message : "Något gick fel.");
      if (!(e instanceof ApiError)) {
        setChosen(null);
      }
    }
  }

  if (room === undefined) {
    return (
      <main className={styles.screen}>
        <p className={styles.hint}>Ansluter...</p>
      </main>
    );
  }

  if (room === null || !me) {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Rummet finns inte längre</h1>
        <button className={styles.button} onClick={onLeave} type="button">
          Gå med i ett nytt rum
        </button>
      </main>
    );
  }

  if (room.state === "Reveal" && room.reveal) {
    const gained = room.reveal.gained[playerId] ?? 0;
    const answered =
      room.answered[playerId] ||
      chosen?.startedAt === room.currentQuestion?.startedAt;

    return (
      <main className={styles.screen}>
        <p className={styles.result} data-correct={gained > 0}>
          {gained > 0 ? "Rätt!" : answered ? "Fel" : "Inget svar"}
        </p>
        {gained > 0 && <p className={styles.hint}>+{gained} poäng</p>}
        <p className={styles.hint}>
          Totalt: {score} poäng · Plats {rank}
        </p>
      </main>
    );
  }

  if (room.state === "Finished") {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Plats {rank}</h1>
        <p className={styles.hint}>{score} poäng</p>
        <p className={styles.hint}>Väntar på att TV:n startar ett nytt spel...</p>
        <button className={styles.linkButton} onClick={onLeave} type="button">
          Lämna rummet
        </button>
      </main>
    );
  }

  if (question) {
    return (
      <main className={`${styles.screen} ${styles.controller}`}>
        <TimerBar endsAt={question.endsAt} startedAt={question.startedAt} />
        <AnswerOptions
          buttonsOnly
          locked={locked}
          onSelect={handleSelect}
          options={question.options}
          selected={submitted ? chosen.option : null}
        />
        <p className={styles.hint}>
          {answerError ||
            (locked ? "Svar skickat – väntar på de andra" : "Välj ett svar")}
        </p>
      </main>
    );
  }

  return (
    <main className={styles.screen}>
      <h1 className={styles.title}>Hej {me.name}!</h1>
      <p className={styles.hint}>
        Du är med i rum {code}. Väntar på att spelet ska starta.
      </p>
      <p className={styles.hint}>{room.players.length} spelare i rummet</p>
      <button className={styles.linkButton} onClick={onLeave} type="button">
        Lämna rummet
      </button>
    </main>
  );
}
