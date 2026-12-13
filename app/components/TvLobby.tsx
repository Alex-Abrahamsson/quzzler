"use client";

import { useEffect, useState } from "react";
import { QRCodeSVG } from "qrcode.react";
import { onValue, ref } from "firebase/database";
import { getFirebaseDatabase } from "../lib/firebase/client";
import {
  ApiError,
  advanceRoom,
  createRoom,
  restartRoom,
  startRoom,
} from "../lib/api";
import { hostSession, type HostSession } from "../lib/session";
import { useRoom, type Room } from "../lib/useRoom";
import { gameModes, roundDetails, type GameMode } from "../lib/rounds";
import QuestionContent from "./QuestionContent";
import TimerBar from "./TimerBar";
import SpinWheel from "./SpinWheel";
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
    (a, b) => Number(room.eliminationWinners?.includes(b.id) ?? false) -
      Number(room.eliminationWinners?.includes(a.id) ?? false) ||
      (room.scores[b.id] ?? 0) - (room.scores[a.id] ?? 0),
  );

  return (
    <ol className={styles.scoreboard}>
      {ranked.map((player) => (
        <li key={player.id}>
          <span>{player.name}{room.lives && ` · ${room.lives[player.id]} liv`}</span>
          <span>
            {showGained && room.reveal?.bets && (
              <small>Insats: {room.reveal.bets[player.id] ?? 0} · </small>
            )}
            {showGained && (room.reveal?.gained[player.id] ?? 0) !== 0 && (
              <em data-negative={(room.reveal?.gained[player.id] ?? 0) < 0}>
                {(room.reveal?.gained[player.id] ?? 0) > 0 ? "+" : ""}{room.reveal?.gained[player.id]}{" "}
              </em>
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
  const [mode, setMode] = useState<GameMode>("Mixed");
  const [serverOffset, setServerOffset] = useState(0);
  const round = room?.rounds[room.roundIndex];

  useEffect(() => onValue(
    ref(getFirebaseDatabase(), ".info/serverTimeOffset"),
    (snapshot) => setServerOffset(Number(snapshot.val()) || 0),
  ), []);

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
      await startRoom(code, hostKey, mode);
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
  const startedAt = room?.currentQuestion?.startedAt;
  const introEndsAt = room?.introEndsAt;
  const bettingStartedAt = room?.betting?.startedAt;
  const bettingEndsAt = room?.betting?.endsAt;
  const bonusDeadline = state === "BonusOffer" ? room?.bonus?.endsAt
    : state === "BonusReveal" ? room?.bonus?.resultEndsAt : undefined;
  const wheelDeadline = state === "WheelSpinning" ? room?.wheel?.stopDeadlineAt
    : state === "WheelStopping" ? room?.wheel?.endsAt
    : state === "WheelResult" ? room?.wheel?.resultEndsAt : undefined;
  const activePlayers = room?.lives ? players.filter((player) => (room.lives?.[player.id] ?? 0) > 0).length : players.length;
  const everyoneAnswered = state === "BonusPlaying"
    ? Boolean(room?.bonus && room.answered[room.bonus.winnerId])
    : activePlayers > 0 && answeredCount >= activePlayers;
  const betCount = Object.keys(room?.betPlaced ?? {}).length;
  const everyoneBet = players.length > 0 && betCount >= players.length;

  useEffect(() => {
    let delay: number;
    if ((state === "Playing" || state === "BonusPlaying") && endsAt !== undefined) {
      delay = everyoneAnswered ? 1000 : Math.max(0, endsAt - Date.now() - serverOffset) + 300;
    } else if (state === "Reveal") {
      delay = REVEAL_MS;
    } else if (state === "RoundIntro" && introEndsAt != null) {
      delay = Math.max(0, introEndsAt - Date.now() - serverOffset) + 300;
    } else if (state === "Betting" && bettingEndsAt != null) {
      delay = everyoneBet ? 1000 : Math.max(0, bettingEndsAt - Date.now() - serverOffset) + 300;
    } else if ((state === "BonusOffer" || state === "BonusReveal") && bonusDeadline != null) {
      delay = Math.max(0, bonusDeadline - Date.now() - serverOffset) + 300;
    } else if ((state === "WheelSpinning" || state === "WheelStopping" || state === "WheelResult") &&
               wheelDeadline != null) {
      delay = Math.max(0, wheelDeadline - Date.now() - serverOffset) + 300;
    } else {
      return;
    }

    let retryTimer: ReturnType<typeof setTimeout> | undefined;
    let active = true;
    const timer = setTimeout(() => {
      // The server decides; if it is not ready yet (e.g. clock skew), try again.
      advanceRoom(code, hostKey, state, startedAt ?? bettingStartedAt ?? introEndsAt ?? null).then(() => {
        if (active) setError("");
      }).catch((e: unknown) => {
        if (!active) return;
        setError(e instanceof ApiError ? e.message : "Något gick fel.");
        retryTimer = setTimeout(() => setRetry((r) => r + 1), 1000);
      });
    }, delay);

    return () => {
      active = false;
      clearTimeout(timer);
      clearTimeout(retryTimer);
    };
  }, [state, questionIndex, endsAt, startedAt, introEndsAt, bettingStartedAt, bettingEndsAt, bonusDeadline,
    wheelDeadline, serverOffset, everyoneAnswered, everyoneBet, code, hostKey, retry]);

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

  if (room?.state === "RoundIntro" && round) {
    const details = roundDetails[round.type];
    return (
      <main className={styles.screen}>
        <p className={styles.hint}>Runda {round.index + 1} av {room.rounds.length}</p>
        <h1 className={styles.title}>{details.title}</h1>
        <p className={styles.hint}>{details.rules}</p>
        <p className={styles.hint}>{round.questionCount} frågor – gör er redo!</p>
        <Scoreboard room={room} />
        {error && <p className={styles.error}>{error}</p>}
      </main>
    );
  }

  if (room?.state === "Betting" && room.betting) {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Slutrunda</h1>
        <h2 className={styles.question}>Kategori: {room.betting.category}</h2>
        <p className={styles.hint}>Satsa på mobilen innan frågan visas!</p>
        <TimerBar startedAt={room.betting.startedAt} endsAt={room.betting.endsAt} />
        <p className={styles.hint}>{betCount} av {players.length} har satsat</p>
        <Scoreboard room={room} />
        {error && <p className={styles.error}>{error}</p>}
      </main>
    );
  }

  if (room?.state === "BonusOffer" && room.bonus) {
    const bonus = room.bonus;
    const winner = players.find((player) => player.id === bonus.winnerId)?.name;
    return (
      <main className={styles.screen}>
        <h1 className={styles.question}>{winner}: Dubbelt eller inget?</h1>
        <p className={styles.hint}>Behåll {bonus.pointsAtRisk} poäng eller chansa på {bonus.pointsAtRisk * 2}!</p>
        <p className={styles.hint}>Välj på mobilen. Bara frågevinsten riskeras.</p>
        <TimerBar startedAt={bonus.startedAt} endsAt={bonus.endsAt} />
        {error && <p className={styles.error}>{error}</p>}
      </main>
    );
  }

  if ((room?.state === "Playing" || room?.state === "BonusPlaying") && room.currentQuestion) {
    const bonusPlaying = room.state === "BonusPlaying";
    return (
      <main className={styles.screen}>
        {round && (
          <h2 className={styles.subtitle}>
            Runda {round.index + 1} av {room.rounds.length} · {roundDetails[round.type].title}
          </h2>
        )}
        <p className={styles.hint}>
          {bonusPlaying
            ? `Bonusfråga – bara ${players.find((player) => player.id === room.bonus?.winnerId)?.name} får svara`
            : `Fråga ${room.currentQuestion.index + 1 - (round?.firstQuestionIndex ?? 0)} av ${round?.questionCount ?? room.questionCount}`}
        </p>
        <h1 className={styles.question}>{room.currentQuestion.text}</h1>
        {room.suddenDeath && <p className={styles.hint}>Utslagsfråga! De kvarvarande har ett liv var.</p>}
        <TimerBar
          endsAt={room.currentQuestion.endsAt}
          startedAt={room.currentQuestion.startedAt}
        />
        <QuestionContent key={room.currentQuestion.startedAt} question={room.currentQuestion} />
        <p className={styles.hint}>
          {answeredCount} av {bonusPlaying ? 1 : activePlayers} har svarat
        </p>
        {error && <p className={styles.error}>{error}</p>}
      </main>
    );
  }

  if ((room?.state === "Reveal" || room?.state === "BonusReveal") && room.currentQuestion && room.reveal) {
    return (
      <main className={styles.screen}>
        {room.state === "BonusReveal" && (
          <h2 className={styles.subtitle}>{(room.bonus?.delta ?? 0) > 0 ? "Vinsten är dubblad!" : "Bonusvinsten är förlorad"}</h2>
        )}
        <h1 className={styles.question}>{room.currentQuestion.text}</h1>
        <QuestionContent key={room.currentQuestion.startedAt} question={room.currentQuestion} reveal={room.reveal} />
        {room.reveal.numbers && (
          <p className={styles.hint}>{players.map((player) => `${player.name}: ${room.reveal?.numbers?.[player.id] ?? "inget svar"}`).join(" · ")}</p>
        )}
        <Scoreboard room={room} showGained />
        {error && <p className={styles.error}>{error}</p>}
      </main>
    );
  }

  if (room?.wheel && (room.state === "WheelSpinning" || room.state === "WheelStopping" || room.state === "WheelResult")) {
    const wheel = room.wheel;
    const winner = players.find((player) => player.id === wheel.winnerId)?.name;
    const targetId = wheel.targetIndex != null ? wheel.candidateIds[wheel.targetIndex] : undefined;
    const target = targetId
      ? players.find((player) => player.id === targetId)?.name
      : undefined;
    const settled = room.state === "WheelResult";
    return (
      <main className={styles.screen}>
        <h1 className={styles.question}>
          {settled ? `${winner} stjäl ${wheel.amount} poäng från ${target}!` : `${winner} är poängtjuven!`}
        </h1>
        <SpinWheel wheel={wheel} players={players} settled={settled} />
        {room.state === "WheelSpinning" && (
          <>
            <p className={styles.hint}>{winner}, tryck på Stopp på din mobil!</p>
            <TimerBar startedAt={wheel.startedAt} endsAt={wheel.stopDeadlineAt} />
          </>
        )}
        {room.state === "WheelStopping" && <p className={styles.hint}>Hjulet saktar ner...</p>}
        {settled && <Scoreboard room={room} />}
        {error && <p className={styles.error}>{error}</p>}
      </main>
    );
  }

  if (room?.state === "Finished") {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Slutresultat</h1>
        {room.eliminationWinners && (
          <h2 className={styles.subtitle}>
            Rundvinnare: {players.filter((player) => room.eliminationWinners?.includes(player.id)).map((player) => player.name).join(", ")}
          </h2>
        )}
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
      <fieldset className={styles.modes} disabled={busy}>
        <legend>Spelform</legend>
        {gameModes.map((option) => (
          <label key={option.mode}>
            <input
              type="radio"
              name="mode"
              value={option.mode}
              checked={mode === option.mode}
              onChange={() => setMode(option.mode)}
            />
            {option.title}
          </label>
        ))}
      </fieldset>
      {mode === "Mixed" && (
        <p className={styles.hint}>Quiz → Snabbast först → Poängtjuven → Dubbelt eller inget → Slutrunda</p>
      )}
      {mode === "Final" && <p className={styles.hint}>En finalfråga. Alla börjar med 1000 poäng att satsa.</p>}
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
