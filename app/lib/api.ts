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
) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/answer`, {
    playerId,
    optionIndex,
  });
}

export async function restartRoom(code: string, hostKey: string) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/restart`, {
    hostKey,
  });
}

export async function advanceRoom(code: string, hostKey: string) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/advance`, {
    hostKey,
  });
}

export async function startRoom(code: string, hostKey: string) {
  await post<unknown>(`/api/rooms/${encodeURIComponent(code)}/start`, {
    hostKey,
  });
}

export function joinRoom(code: string, name: string) {
  return post<{ code: string; playerId: string }>(
    `/api/rooms/${encodeURIComponent(code)}/join`,
    { name },
  );
}
