"use client";

import { useEffect, useState, type FormEvent } from "react";
import { ApiError, joinRoom, sendAnswer, stopWheel } from "../lib/api";
import { playerSession, type PlayerSession } from "../lib/session";
import { useRoom } from "../lib/useRoom";
import { roundDetails } from "../lib/rounds";
import AnswerOptions from "./AnswerOptions";
import TimerBar from "./TimerBar";
import BetControls from "./BetControls";
import BonusControls from "./BonusControls";
import FormatControls from "./FormatControls";
import JeopardyControls from "./JeopardyControls";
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
        playerKey={joined.playerKey}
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
  playerKey,
  onLeave,
}: {
  code: string;
  playerId: string;
  playerKey?: string;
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
  const [stopRequestedAt, setStopRequestedAt] = useState<number | null>(null);
  const [wheelError, setWheelError] = useState<{ startedAt: number; message: string } | null>(null);

  const question = room?.state === "Playing" ||
    (room?.state === "BonusPlaying" && room.bonus?.winnerId === playerId) ? room.currentQuestion : null;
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
      await sendAnswer(code, playerId, option, playerKey, question.startedAt);
    } catch (e) {
      setAnswerError(e instanceof ApiError ? e.message : "Något gick fel.");
      if (!(e instanceof ApiError)) {
        setChosen(null);
      }
    }
  }

  async function handleStop() {
    if (!room?.wheel || !playerKey || stopRequestedAt === room.wheel.startedAt) return;
    const startedAt = room.wheel.startedAt;
    setStopRequestedAt(startedAt);
    setWheelError(null);
    try {
      await stopWheel(code, playerId, playerKey, startedAt);
    } catch (e) {
      setWheelError({ startedAt, message: e instanceof ApiError ? e.message : "Något gick fel." });
      setStopRequestedAt(null);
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

  if (room.state === "RoundIntro") {
    const round = room.rounds[room.roundIndex];
    return (
      <main className={styles.screen}>
        <p className={styles.hint}>Runda {room.roundIndex + 1} av {room.rounds.length}</p>
        <h1 className={styles.title}>{round ? roundDetails[round.type].title : "Gör dig redo!"}</h1>
        {round && <p className={styles.hint}>{roundDetails[round.type].rules}</p>}
        <p className={styles.hint}>Titta på TV:n. Frågorna börjar snart!</p>
        <p className={styles.hint}>Totalt: {score} poäng</p>
      </main>
    );
  }

  if (room.state === "Betting" && room.betting) {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Slutrunda</h1>
        <p className={styles.hint}>Kategori: {room.betting.category}</p>
        <TimerBar startedAt={room.betting.startedAt} endsAt={room.betting.endsAt} />
        <BetControls
          key={room.betting.startedAt} code={code} playerId={playerId} playerKey={playerKey}
          balance={score} betting={room.betting} submitted={Boolean(room.betPlaced[playerId])}
        />
      </main>
    );
  }

  if (room.state === "BonusOffer" && room.bonus) {
    const bonus = room.bonus;
    const winner = room.players.find((player) => player.id === bonus.winnerId)?.name;
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>{bonus.winnerId === playerId ? "Dubbelt eller inget?" : `${winner} får chansa!`}</h1>
        <p className={styles.hint}>{bonus.pointsAtRisk} poäng kan bli {bonus.pointsAtRisk * 2}!</p>
        <TimerBar startedAt={bonus.startedAt} endsAt={bonus.endsAt} />
        {bonus.winnerId === playerId
          ? <BonusControls key={bonus.startedAt} code={code} playerId={playerId} playerKey={playerKey} bonus={bonus} />
          : <p className={styles.hint}>Titta på TV:n medan vinnaren väljer.</p>}
      </main>
    );
  }

  if (room.state === "BonusPlaying" && room.bonus?.winnerId !== playerId) {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>Bonusfråga!</h1>
        <p className={styles.hint}>Bara vinnaren får svara. Titta på TV:n!</p>
        <p className={styles.hint}>Totalt: {score} poäng</p>
      </main>
    );
  }

  if ((room.state === "Reveal" || room.state === "BonusReveal") && room.reveal) {
    const gained = room.reveal.gained[playerId] ?? 0;
    const answered =
      room.answered[playerId] ||
      chosen?.startedAt === room.currentQuestion?.startedAt;

    const correct = room.reveal.correct?.[playerId] ?? gained > 0;
    const watchingBonus = room.state === "BonusReveal" && room.bonus?.winnerId !== playerId;
    return (
      <main className={styles.screen}>
        <p className={styles.result} data-correct={watchingBonus ? undefined : correct}>
          {watchingBonus ? "Bonusfrågan är avgjord!" : correct ? "Rätt!" : answered ? "Fel" : "Inget svar"}
        </p>
        {gained !== 0 && <p className={styles.hint}>{gained > 0 ? "+" : ""}{gained} poäng</p>}
        {room.reveal.bets && <p className={styles.hint}>Din insats: {room.reveal.bets[playerId] ?? 0} poäng</p>}
        {room.currentQuestion?.kind === "Number" && (
          <p className={styles.hint}>{correct ? "Du var närmast!" : "En annan gissning var närmare."}</p>
        )}
        {room.lives && <p className={styles.hint}>{room.lives[playerId]} liv kvar{room.lives[playerId] === 0 ? " – utslagen ur rundan" : ""}</p>}
        <p className={styles.hint}>
          Totalt: {score} poäng · Plats {rank}
        </p>
      </main>
    );
  }

  if (room.wheel && (room.state === "WheelSpinning" || room.state === "WheelStopping" || room.state === "WheelResult")) {
    const wheel = room.wheel;
    const isWinner = wheel.winnerId === playerId;
    const targetId = wheel.targetIndex != null ? wheel.candidateIds[wheel.targetIndex] : null;
    const winner = room.players.find((player) => player.id === wheel.winnerId)?.name;
    const result = room.state === "WheelResult";
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>
          {result ? isWinner ? `Du stal ${wheel.amount} poäng!`
            : targetId === playerId ? `Du tappade ${wheel.amount} poäng!` : "Hjulet har stannat!"
            : isWinner ? "Du är poängtjuven!" : `${winner} snurrar hjulet`}
        </h1>
        {room.state === "WheelSpinning" && (
          <>
            <TimerBar startedAt={wheel.startedAt} endsAt={wheel.stopDeadlineAt} />
            {isWinner ? (
              <>
                <button
                  className={styles.stopButton}
                  disabled={!playerKey || stopRequestedAt === wheel.startedAt}
                  onClick={handleStop}
                  type="button"
                >
                  {stopRequestedAt === wheel.startedAt ? "Stoppar..." : "Stopp"}
                </button>
                {!playerKey && <p className={styles.error}>Din gamla anslutning saknar spelarnyckel. Hjulet stoppas automatiskt; anslut i ett nytt rum för att kunna trycka Stopp.</p>}
              </>
            ) : <p className={styles.hint}>Titta på hjulet på TV:n!</p>}
          </>
        )}
        {room.state === "WheelStopping" && <p className={styles.hint}>Hjulet saktar ner... Titta på TV:n!</p>}
        {wheelError?.startedAt === wheel.startedAt && <p className={styles.error}>{wheelError.message}</p>}
        <p className={styles.hint}>Totalt: {score} poäng · Plats {rank}</p>
      </main>
    );
  }

  if (room.state === "Finished") {
    return (
      <main className={styles.screen}>
        <h1 className={styles.title}>
          {room.eliminationWinners ? room.eliminationWinners.includes(playerId) ? "Rundvinnare!" : "Rundan är klar" : `Plats ${rank}`}
        </h1>
        <p className={styles.hint}>{score} poäng</p>
        <p className={styles.hint}>Väntar på att TV:n startar ett nytt spel...</p>
        <button className={styles.linkButton} onClick={onLeave} type="button">
          Lämna rummet
        </button>
      </main>
    );
  }

  if (room.gameType === "Jeopardy") {
    return (
      <JeopardyControls
        code={code}
        playerId={playerId}
        playerKey={playerKey}
        room={room}
      />
    );
  }

  if (question) {
    if (room.lives && room.lives[playerId] === 0) {
      return (
        <main className={styles.screen}>
          <h1 className={styles.title}>Utslagen!</h1>
          <p className={styles.hint}>Du har inga liv kvar. Följ resten av rundan på TV:n!</p>
          <p className={styles.hint}>{score} poäng</p>
        </main>
      );
    }
    return (
      <main className={`${styles.screen} ${styles.controller}`}>
        <TimerBar endsAt={question.endsAt} startedAt={question.startedAt} />
        {room.lives && <p className={styles.hint}>{room.lives[playerId]} liv kvar</p>}
        {question.kind === "Sort" || question.kind === "Number" ? (
          <FormatControls key={question.startedAt} code={code} playerId={playerId} playerKey={playerKey}
            question={question} submitted={Boolean(room.answered[playerId])} />
        ) : <AnswerOptions
          buttonsOnly
          locked={locked}
          onSelect={handleSelect}
          options={question.options}
          selected={submitted ? chosen.option : null}
        />}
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
