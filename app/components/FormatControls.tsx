"use client";

import { useState, type FormEvent } from "react";
import { ApiError, sendFormatAnswer } from "../lib/api";
import type { Question } from "../lib/useRoom";
import styles from "./FormatControls.module.scss";

const symbols = ["▲", "◆", "●", "■"];

export default function FormatControls({
  code, playerId, playerKey, question, submitted,
}: {
  code: string;
  playerId: string;
  playerKey?: string;
  question: Question;
  submitted: boolean;
}) {
  const [order, setOrder] = useState<number[]>([]);
  const [number, setNumber] = useState("");
  const [busy, setBusy] = useState(false);
  const [sent, setSent] = useState(false);
  const [error, setError] = useState("");
  const locked = busy || sent || submitted;
  async function send(event: FormEvent) {
    event.preventDefault();
    if (locked || !playerKey) return;
    const numeric = Number(number.replace(",", "."));
    if (question.kind === "Number" && (!number.trim() || !Number.isFinite(numeric) || Math.abs(numeric) > 1e12)) {
      setError("Skriv ett giltigt tal mellan -1000000000000 och 1000000000000.");
      return;
    }
    if (question.kind === "Sort" && order.length !== 4) {
      setError("Välj alla fyra symboler i rätt ordning.");
      return;
    }
    setBusy(true);
    setError("");
    try {
      await sendFormatAnswer(code, playerId, playerKey, question.startedAt,
        question.kind === "Sort" ? { order } : { number: numeric });
      setSent(true);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Något gick fel.");
    } finally {
      setBusy(false);
    }
  }
  return (
    <form className={styles.form} onSubmit={send}>
      {question.kind === "Sort" ? (
        <>
          <p>Tryck på symbolerna i rätt ordning.</p>
          <div className={styles.options}>
            {symbols.map((symbol, index) => (
              <button key={symbol} data-option={index + 1} type="button"
                aria-label={`Välj symbol ${index + 1}`}
                disabled={locked || !playerKey || order.includes(index)}
                onClick={() => setOrder((current) => [...current, index])}>
                {symbol}
              </button>
            ))}
          </div>
          <p aria-live="polite">Din ordning: {order.map((index) => symbols[index]).join(" → ") || "Ingen vald"}</p>
          <button type="button" disabled={locked || order.length === 0}
            onClick={() => setOrder((current) => current.slice(0, -1))}>Ångra senaste</button>
        </>
      ) : (
        <>
          <label htmlFor="guess">Din gissning</label>
          <input id="guess" inputMode="decimal" autoComplete="off" required value={number}
            disabled={locked || !playerKey} onChange={(event) => setNumber(event.target.value)} />
        </>
      )}
      <button type="submit" disabled={locked || !playerKey || (question.kind === "Sort" && order.length !== 4)}>
        {sent || submitted ? "Svar skickat" : busy ? "Skickar..." : "Skicka svar"}
      </button>
      {!playerKey && <p className={styles.error}>Anslut i ett nytt rum för att få din privata spelarnyckel.</p>}
      {error && <p className={styles.error}>{error}</p>}
    </form>
  );
}
