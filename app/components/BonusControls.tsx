"use client";

import { useState } from "react";
import { ApiError, chooseBonus } from "../lib/api";
import type { Bonus } from "../lib/useRoom";
import styles from "./JoinForm.module.scss";

export default function BonusControls({
  code, playerId, playerKey, bonus,
}: {
  code: string;
  playerId: string;
  playerKey?: string;
  bonus: Bonus;
}) {
  const [busy, setBusy] = useState(false);
  const [sent, setSent] = useState(false);
  const [error, setError] = useState("");
  async function choose(accept: boolean) {
    if (!playerKey || busy || sent) return;
    setBusy(true);
    setError("");
    try {
      await chooseBonus(code, playerId, playerKey, accept, bonus.startedAt);
      setSent(true);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Något gick fel.");
    } finally {
      setBusy(false);
    }
  }
  return (
    <div className={styles.form}>
      <button className={styles.button} disabled={!playerKey || busy || sent} onClick={() => choose(true)} type="button">
        Chansa – dubbla vinsten
      </button>
      <button className={styles.button} disabled={!playerKey || busy || sent} onClick={() => choose(false)} type="button">
        Behåll {bonus.pointsAtRisk} poäng
      </button>
      <p className={styles.hint}>Inget val i tid: du behåller vinsten.</p>
      {!playerKey && <p className={styles.error}>Din gamla anslutning saknar spelarnyckel. Anslut i ett nytt rum för att kunna välja bonusfrågan.</p>}
      {error && <p className={styles.error}>{error}</p>}
    </div>
  );
}
