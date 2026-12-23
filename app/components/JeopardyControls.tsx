"use client";

import { useState } from "react";
import { ApiError, buzzJeopardy, selectJeopardyCell, sendAnswer, sendJeopardyTextAnswer } from "../lib/api";
import { JeopardyRules } from "../lib/jeopardy";
import type { Room } from "../lib/useRoom";
import AnswerOptions from "./AnswerOptions";
import TimerBar from "./TimerBar";
import styles from "./JoinForm.module.scss";

const ROW_VALUES = [100, 200, 300, 400, 500];

export default function JeopardyControls({
  code,
  playerId,
  playerKey,
  room,
}: {
  code: string;
  playerId: string;
  playerKey?: string;
  room: Room;
}) {
  const [selectedCategory, setSelectedCategory] = useState<{ boardStartedAt: number; index: number } | null>(null);
  const [typedAnswer, setTypedAnswer] = useState<{ questionStartedAt: number; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const question = room.currentQuestion;
  const board = room.jeopardy;
  const categoryIndex = board && selectedCategory?.boardStartedAt === board.boardStartedAt
    ? selectedCategory.index : null;
  const buzzerUsed = board?.buzzedIds.includes(playerId) ?? false;
  const submitted = Boolean(question && room.answered[playerId]);
  const answerText = question && typedAnswer?.questionStartedAt === question.startedAt
    ? typedAnswer.text : "";

  async function runAction(action: () => Promise<void>) {
    setBusy(true);
    setError("");
    try {
      await action();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Något gick fel.");
    } finally {
      setBusy(false);
    }
  }

  if (!board) return null;

  if (room.state === "JeopardyBoard") {
    if (board.chooserId !== playerId) {
      const chooser = room.players.find((player) => player.id === board.chooserId)?.name;
      return (
        <main className={styles.screen}>
          <h1 className={styles.title}>Jeopardy</h1>
          <p className={styles.hint}>{chooser} väljer kategori och poäng på mobilen.</p>
          <p className={styles.hint}>Totalt: {room.scores[playerId] ?? 0} poäng</p>
        </main>
      );
    }

    if (categoryIndex === null) {
      return (
        <main className={styles.screen}>
          <h1 className={styles.title}>Välj kategori</h1>
          <div className={styles.jeopardyCategories}>
            {board.categories.map((category, index) => (
              <button className={styles.linkButton} key={category}
                onClick={() => setSelectedCategory({ boardStartedAt: board.boardStartedAt, index })} type="button">
                {category}
              </button>
            ))}
          </div>
          <p className={styles.hint}>Totalt: {room.scores[playerId] ?? 0} poäng</p>
        </main>
      );
    }

    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>{board.categories[categoryIndex]}</h1>
        <button className={styles.linkButton} onClick={() => setSelectedCategory(null)} type="button">
          Byt kategori
        </button>
        <div className={styles.jeopardyValues}>
          {ROW_VALUES.map((value, row) => {
            const cell = row * board.categories.length + categoryIndex;
            const used = board.usedCells[cell] ?? true;
            return (
              <button
                className={styles.button}
                disabled={busy || used || !playerKey}
                key={value}
                onClick={() => void runAction(async () => {
                  await selectJeopardyCell(code, playerId, playerKey ?? "", cell, board.boardStartedAt);
                })}
                type="button"
              >
                {used ? "—" : value}
              </button>
            );
          })}
        </div>
        {error && <p className={styles.error}>{error}</p>}
      </main>
    );
  }

  if (room.state === "JeopardyReading" && question) {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Läs frågan på TV:n</h1>
        <TimerBar startedAt={question.startedAt} endsAt={question.endsAt} />
        <p className={styles.hint}>Buzzern öppnas när tiden är slut.</p>
      </main>
    );
  }

  if (room.state === "JeopardyBuzz" && question) {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>{buzzerUsed ? "Du har buzzat" : "Redo?"}</h1>
        <TimerBar startedAt={question.endsAt - JeopardyRules.buzzMs} endsAt={question.endsAt} />
        {buzzerUsed ? (
          <p className={styles.hint}>Vänta på nästa fråga.</p>
        ) : (
          <button
            className={styles.stopButton}
            disabled={busy || !playerKey}
            onClick={() => void runAction(async () => {
              await buzzJeopardy(code, playerId, playerKey ?? "", question.startedAt);
            })}
            type="button"
          >
            {busy ? "BUZZAR..." : "BUZZ!"}
          </button>
        )}
        {board.lastAnswerTimedOut && (
          <p className={styles.error}>Svarstiden tog slut. Buzzern är öppen igen!</p>
        )}
        {board.lastAnswerCorrect === false && (
          <p className={styles.error}>
            {room.players.find((player) => player.id === board.lastAnswererId)?.name ?? "Spelaren"} svarade fel. Buzzern är öppen igen!
          </p>
        )}
        {error && <p className={styles.error}>{error}</p>}
      </main>
    );
  }

  if (room.state === "JeopardyAnswer" && question) {
    if (board.answererId !== playerId) {
      const answerer = room.players.find((player) => player.id === board.answererId)?.name;
      return (
        <main className={styles.screen}>
          <h1 className={styles.title}>{answerer} svarar!</h1>
          <TimerBar startedAt={question.endsAt - JeopardyRules.answerMs} endsAt={question.endsAt} />
          <p className={styles.hint}>Totalt: {room.scores[playerId] ?? 0} poäng</p>
        </main>
      );
    }

    return (
      <main className={`${styles.screen} ${styles.controller}`}>
        <TimerBar startedAt={question.endsAt - JeopardyRules.answerMs} endsAt={question.endsAt} />
        {question.kind === "Text" ? (
          <form className={styles.form} onSubmit={(event) => {
            event.preventDefault();
            void runAction(() => sendJeopardyTextAnswer(
              code, playerId, answerText, playerKey ?? "", question.startedAt,
            ));
          }}>
            <input
              aria-label="Ditt svar"
              autoComplete="off"
              autoFocus
              className={`${styles.input} ${styles.jeopardyAnswer}`}
              maxLength={100}
              onChange={(event) => setTypedAnswer({
                questionStartedAt: question.startedAt,
                text: event.currentTarget.value,
              })}
              placeholder="Skriv ditt svar"
              required
              type="text"
              value={answerText}
            />
            <button className={styles.button}
              disabled={busy || submitted || !playerKey || !answerText.trim()} type="submit">
              {busy ? "SKICKAR..." : submitted ? "SKICKAT" : "SVARA"}
            </button>
          </form>
        ) : (
          <AnswerOptions
            buttonsOnly
            locked={busy || submitted}
            onSelect={(optionIndex) => void runAction(async () => {
              await sendAnswer(code, playerId, optionIndex, playerKey, question.startedAt);
            })}
            options={question.options}
          />
        )}
        <p className={styles.hint}>
          {error || (submitted ? "Svar skickat!" : "Välj ditt svar")}
        </p>
      </main>
    );
  }

  if (room.state === "JeopardyReveal" && question && room.reveal) {
    const correct = room.reveal.correct?.[playerId] === true;
    const lastAnswerer = room.players.find((player) => player.id === board.lastAnswererId)?.name;
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>
          {correct ? "Rätt!" : board.lastAnswerTimedOut ? "Svarstiden tog slut"
            : board.lastAnswerCorrect === false && lastAnswerer
              ? `${lastAnswerer} svarade fel` : "Ingen svarade rätt"}
        </h1>
        {question.kind === "Text" ? (
          <p className={styles.hint}>Rätt svar: {room.reveal.correctAnswer}</p>
        ) : (
          <AnswerOptions correct={room.reveal.correctIndex} large options={question.options} />
        )}
        {room.reveal.gained[playerId] !== undefined && room.reveal.gained[playerId] !== 0 && (
          <p className={styles.hint}>{room.reveal.gained[playerId]} poäng</p>
        )}
        <p className={styles.hint}>Totalt: {room.scores[playerId] ?? 0} poäng</p>
      </main>
    );
  }

  return (
    <main className={styles.screen}>
      <h1 className={styles.title}>Jeopardy</h1>
      <p className={styles.hint}>Väntar på TV:n.</p>
    </main>
  );
}
