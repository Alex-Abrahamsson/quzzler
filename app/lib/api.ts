import type { GameMode } from "./rounds";

const baseUrl = process.env.NEXT_PUBLIC_API_BASE_URL;

export class ApiError extends Error {}

async function post<T>(path: string, body?: unknown): Promise<T> {
  if (!baseUrl) {
    throw new ApiError("NEXT_PUBLIC_API_BASE_URL saknas.");
  }

  let response: Response;
  try {
    response = await fetch(`${baseUrl}${path}`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiError("Kunde inte nå servern.");
  }

  if (response.status === 204) {
    return undefined as T;
  }

  const data = (await response.json().catch(() => null)) as
    | (T & { error?: string })
    | null;

  if (!response.ok || !data) {
    throw new ApiError(data?.error ?? "Något gick fel.");
  }

  return data;
}

export function createRoom() {
  return post<{ code: string; hostKey: string }>("/api/rooms");
}

export async function sendAnswer(
  code: string,
  playerId: string,
  optionIndex: number,
  playerKey?: string,
  questionStartedAt?: number,
) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/answer`, {
    playerId,
    optionIndex,
    playerKey,
    questionStartedAt,
  });
}

export async function sendJeopardyTextAnswer(
  code: string, playerId: string, answerText: string, playerKey: string, questionStartedAt: number,
) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/answer`, {
    playerId, answerText, playerKey, questionStartedAt,
  });
}

export async function sendFormatAnswer(
  code: string, playerId: string, playerKey: string, questionStartedAt: number,
  answer: { order: number[]; number?: never } | { number: number; order?: never },
) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/answer`, {
    playerId, playerKey, questionStartedAt, ...answer,
  });
}

export async function placeBet(code: string, playerId: string, playerKey: string, amount: number, bettingStartedAt: number) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/bet`, {
    playerId, playerKey, amount, bettingStartedAt,
  });
}

export async function chooseBonus(code: string, playerId: string, playerKey: string, accept: boolean, offerStartedAt: number) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/bonus/choice`, {
    playerId, playerKey, accept, offerStartedAt,
  });
}

export async function stopWheel(code: string, playerId: string, playerKey: string, wheelStartedAt: number) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/wheel/stop`, {
    playerId,
    playerKey,
    wheelStartedAt,
  });
}

export async function restartRoom(code: string, hostKey: string) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/restart`, {
    hostKey,
  });
}

export async function endRoom(code: string, hostKey: string) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/end`, {
    hostKey,
  });
}

export async function advanceRoom(
  code: string, hostKey: string, expectedState: string, expectedVersion: number | null,
) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/advance`, {
    hostKey,
    expectedState,
    expectedVersion,
  });
}

export async function startRoom(
  code: string, hostKey: string, mode: GameMode = "Standard", gameType: "Quiz" | "Jeopardy" = "Quiz",
) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/start`, {
    hostKey,
    mode,
    gameType,
  });
}

export async function selectJeopardyCell(
  code: string, playerId: string, playerKey: string, cellIndex: number, boardStartedAt: number,
) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/jeopardy/select`, {
    playerId, playerKey, cellIndex, boardStartedAt,
  });
}

export async function buzzJeopardy(
  code: string, playerId: string, playerKey: string, questionStartedAt: number,
) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/jeopardy/buzz`, {
    playerId, playerKey, questionStartedAt,
  });
}

export function joinRoom(code: string, name: string) {
  return post<{ code: string; playerId: string; playerKey: string }>(
    `/api/rooms/${encodeURIComponent(code)}/join`,
    { name },
  );
}
