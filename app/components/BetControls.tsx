"use client";

import { useState, type FormEvent } from "react";
import { ApiError, placeBet } from "../lib/api";
import type { Betting } from "../lib/useRoom";
import styles from "./JoinForm.module.scss";

export default function BetControls({
  code, playerId, playerKey, balance, betting, submitted,
}: {
  code: string;
  playerId: string;
  playerKey?: string;
  balance: number;
  betting: Betting;
  submitted: boolean;
}) {
  const [amount, setAmount] = useState("0");
  const [busy, setBusy] = useState(false);
  const [sent, setSent] = useState(false);
  const [error, setError] = useState("");
  const locked = busy || sent || submitted;

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    if (!playerKey || locked) return;
    const bet = Number(amount);
    if (!amount.trim() || !Number.isInteger(bet) || bet < 0 || bet > balance) {
      setError("Satsa ett heltal mellan 0 och dina tillgängliga poäng.");
      return;
    }
    setBusy(true);
    setError("");
    try {
      await placeBet(code, playerId, playerKey, bet, betting.startedAt);
      setSent(true);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Något gick fel.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className={styles.form} onSubmit={handleSubmit}>
      <label htmlFor="bet">Din insats (0–{balance} poäng)</label>
      <input
        id="bet" className={styles.input} type="number" inputMode="numeric"
        min={0} max={balance} step={1} required value={amount}
        disabled={locked || !playerKey} onChange={(event) => setAmount(event.target.value)}
      />
      <button className={styles.button} type="button" disabled={locked || !playerKey} onClick={() => setAmount(String(balance))}>
        Satsa allt
      </button>
      <button className={styles.button} type="submit" disabled={locked || !playerKey}>
        {sent || submitted ? "Satsning skickad" : busy ? "Skickar..." : "Bekräfta satsning"}
      </button>
      <p className={styles.hint}>Din insats är hemlig. Ingen satsning i tid räknas som 0.</p>
      {!playerKey && <p className={styles.error}>Din gamla anslutning saknar spelarnyckel. Anslut i ett nytt rum för att kunna satsa och svara i finalen.</p>}
      {error && <p className={styles.error}>{error}</p>}
    </form>
  );
}
