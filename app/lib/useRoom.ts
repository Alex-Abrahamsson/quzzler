"use client";

import { useEffect, useState } from "react";
import { onValue, ref } from "firebase/database";
import { getFirebaseDatabase } from "./firebase/client";

export type Player = { id: string; name: string; joinedAt: number };

export type Question = {
  index: number;
  text: string;
  options: string[];
  startedAt: number;
  endsAt: number;
};

export type Reveal = {
  correctIndex: number;
  counts: number[];
  gained: Record<string, number>;
};

export type Room = {
  code: string;
  state: "Waiting" | "Playing" | "Reveal" | "Finished";
  players: Player[];
  answered: Record<string, boolean>;
  scores: Record<string, number>;
  reveal: Reveal | null;
  currentQuestion: Question | null;
  questionCount: number;
};

type RoomSnapshot = {
  code: string;
  state: Room["state"];
  players?: Record<string, Player>;
  answered?: Record<string, boolean>;
  scores?: Record<string, number>;
  reveal?: Reveal;
  questionCount?: number;
  currentQuestion?: Question;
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
          currentQuestion: value.currentQuestion ?? null,
          answered: value.answered ?? {},
          scores: value.scores ?? {},
          reveal: value.reveal ?? null,
          questionCount: value.questionCount ?? 0,
          players: Object.values(value.players ?? {}).sort(
            (a, b) => a.joinedAt - b.joinedAt,
          ),
        },
      );
    });
  }, [code]);

  return room;
}
