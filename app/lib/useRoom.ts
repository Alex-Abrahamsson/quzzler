"use client";

import { useEffect, useState } from "react";
import { onValue, ref } from "firebase/database";
import { getFirebaseDatabase } from "./firebase/client";
import type { Round } from "./rounds";

export type Player = { id: string; name: string; joinedAt: number };

export type JeopardyBoard = {
  categories: string[];
  usedCells: boolean[];
  chooserId: string;
  boardStartedAt: number;
  selectedCell?: number;
  answererId?: string;
  buzzedIds: string[];
  phaseEndsAt?: number;
  lastAnswererId?: string;
  lastAnswerCorrect?: boolean;
  lastAnswerTimedOut?: boolean;
};

export type Question = {
  index: number;
  text: string;
  options: string[];
  startedAt: number;
  endsAt: number;
  kind?: "Choice" | "Sort" | "Number" | "Image" | "Audio" | "Text";
  mediaUrl?: string;
};

export type Reveal = {
  correctIndex: number;
  counts: number[];
  gained: Record<string, number>;
  correct?: Record<string, boolean>;
  bets?: Record<string, number>;
  correctOrder?: number[];
  correctNumber?: number;
  numbers?: Record<string, number>;
  correctAnswer?: string;
};

export type Wheel = {
  winnerId: string;
  candidateIds: string[];
  startedAt: number;
  stopDeadlineAt: number;
  stoppedAt?: number;
  endsAt?: number;
  stopAngle?: number;
  endAngle?: number;
  targetIndex?: number;
  amount?: number;
  resultEndsAt?: number;
};

export type Room = {
  code: string;
  state: "Waiting" | "RoundIntro" | "Betting" | "Playing" | "Reveal" | "WheelSpinning" | "WheelStopping" | "WheelResult" | "BonusOffer" | "BonusPlaying" | "BonusReveal" | "Finished" | "JeopardyBoard" | "JeopardyReading" | "JeopardyBuzz" | "JeopardyAnswer" | "JeopardyReveal";
  gameType: "Quiz" | "Jeopardy" | null;
  players: Player[];
  answered: Record<string, boolean>;
  scores: Record<string, number>;
  reveal: Reveal | null;
  currentQuestion: Question | null;
  questionCount: number;
  rounds: Round[];
  roundIndex: number;
  introEndsAt: number | null;
  wheel: Wheel | null;
  betting: Betting | null;
  betPlaced: Record<string, boolean>;
  bonus: Bonus | null;
  lives: Record<string, number> | null;
  eliminationWinners: string[] | null;
  suddenDeath: boolean;
  jeopardy: JeopardyBoard | null;
};

export type Betting = { questionIndex: number; category: string; startedAt: number; endsAt: number };
export type Bonus = {
  winnerId: string;
  pointsAtRisk: number;
  startedAt: number;
  endsAt: number;
  delta?: number;
  resultEndsAt?: number;
};

type RoomSnapshot = {
  code: string;
  state: Room["state"];
  gameType?: Room["gameType"];
  players?: Record<string, Player>;
  answered?: Record<string, boolean>;
  scores?: Record<string, number>;
  reveal?: Omit<Reveal, "counts"> & { counts?: number[] };
  questionCount?: number;
  rounds?: Round[];
  roundIndex?: number;
  introEndsAt?: number;
  wheel?: Wheel;
  betting?: Betting;
  betPlaced?: Record<string, boolean>;
  bonus?: Bonus;
  lives?: Record<string, number>;
  eliminationWinners?: string[];
  suddenDeath?: boolean;
  jeopardy?: Omit<JeopardyBoard, "buzzedIds"> & { buzzedIds?: string[] };
  currentQuestion?: Omit<Question, "options"> & { options?: string[] };
};

// undefined = loading, null = room does not exist
export function useRoom(code: string): Room | null | undefined {
  const [room, setRoom] = useState<Room | null | undefined>(undefined);

  useEffect(() => {
    return onValue(ref(getFirebaseDatabase(), `rooms/${code}`), (snapshot) => {
      const value = snapshot.val() as RoomSnapshot | null;
      setRoom(
        value && {
          code: value.code,
          state: value.state,
          gameType: value.gameType ?? null,
          currentQuestion: value.currentQuestion
            ? { ...value.currentQuestion, options: value.currentQuestion.options ?? [] } : null,
          answered: value.answered ?? {},
          scores: value.scores ?? {},
          reveal: value.reveal ? { ...value.reveal, counts: value.reveal.counts ?? [] } : null,
          questionCount: value.questionCount ?? 0,
          rounds: value.rounds ?? [],
          roundIndex: value.roundIndex ?? 0,
          introEndsAt: value.introEndsAt ?? null,
          wheel: value.wheel ?? null,
          betting: value.betting ?? null,
          betPlaced: value.betPlaced ?? {},
          bonus: value.bonus ?? null,
          lives: value.lives ?? null,
          eliminationWinners: value.eliminationWinners ?? null,
          suddenDeath: value.suddenDeath ?? false,
          jeopardy: value.jeopardy ? { ...value.jeopardy, buzzedIds: value.jeopardy.buzzedIds ?? [] } : null,
          players: Object.values(value.players ?? {}).sort(
            (a, b) => a.joinedAt - b.joinedAt,
          ),
        },
      );
    });
  }, [code]);

  return room;
}
