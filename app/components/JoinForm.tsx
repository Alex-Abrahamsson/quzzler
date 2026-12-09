"use client";

import { useState, type FormEvent } from "react";
import { ApiError, joinRoom, sendAnswer } from "../lib/api";
import { useRoom } from "../lib/useRoom";
import AnswerOptions from "./AnswerOptions";
import styles from "./JoinForm.module.scss";

export default function JoinForm() {
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [joined, setJoined] = useState<{ code: string; playerId: string } | null>(
    null,
  );
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError("");
    try {
      setJoined(await joinRoom(code.trim().toUpperCase(), name.trim()));
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Något gick fel.");
    } finally {
      setBusy(false);
    }
  }

  if (joined) {
    return <Waiting code={joined.code} playerId={joined.playerId} />;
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

function Waiting({ code, playerId }: { code: string; playerId: string }) {
  const room = useRoom(code);
  const me = room?.players.find((player) => player.id === playerId);
  const [chosen, setChosen] = useState<{
    question: number;
    option: number;
  } | null>(null);
  const [answerError, setAnswerError] = useState("");

  const question = room?.state === "Playing" ? room.currentQuestion : null;
  const submitted = question && chosen?.question === question.index;
  const locked = Boolean(question && (submitted || room?.answered[playerId]));

  async function handleSelect(option: number) {
    if (!question) {
      return;
    }

    setChosen({ question: question.index, option });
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

  const score = room?.scores[playerId] ?? 0;

  if (room?.state === "Reveal" && room.reveal) {
    const gained = room.reveal.gained[playerId] ?? 0;
    const answered = room.answered[playerId] || chosen !== null;

    return (
      <main className={styles.screen}>
        <p className={styles.result} data-correct={gained > 0}>
          {gained > 0 ? "Rätt!" : answered ? "Fel" : "Inget svar"}
        </p>
        {gained > 0 && <p className={styles.hint}>+{gained} poäng</p>}
        <p className={styles.hint}>Totalt: {score} poäng</p>
      </main>
    );
  }

  if (room?.state === "Finished" && me) {
    const rank =
      1 + room.players.filter((p) => (room.scores[p.id] ?? 0) > score).length;

    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Plats {rank}</h1>
        <p className={styles.hint}>{score} poäng</p>
      </main>
    );
  }

  return (
    <main className={`${styles.screen} ${question ? styles.controller : ""}`}>
      {question ? (
        <>
          <AnswerOptions
            buttonsOnly
            locked={locked}
            onSelect={handleSelect}
            options={question.options}
            selected={submitted ? chosen.option : null}
          />
          {answerError && <p className={styles.error}>{answerError}</p>}
        </>
      ) : (
        <>
          <h1 className={styles.title}>
            {me ? `Hej ${me.name}!` : "Ansluter..."}
          </h1>
          <p className={styles.hint}>
            Du är med i rum {code}. Väntar på att spelet ska starta.
          </p>
          <p className={styles.hint}>
            {room ? `${room.players.length} spelare i rummet` : ""}
          </p>
        </>
      )}
    </main>
  );
}
