export type PlayerSession = { code: string; playerId: string; playerKey?: string };
export type HostSession = { code: string; hostKey: string };

const PLAYER_KEY = "quzzler.player";
const HOST_KEY = "quzzler.host";

function load<T>(key: string): T | null {
  try {
    const raw = localStorage.getItem(key);
    return raw ? (JSON.parse(raw) as T) : null;
  } catch {
    return null;
  }
}

function save(key: string, value: unknown) {
  try {
    localStorage.setItem(key, JSON.stringify(value));
  } catch {
    // Private mode or full storage: the game still works without resume.
  }
}

function clear(key: string) {
  try {
    localStorage.removeItem(key);
  } catch {}
}

export const playerSession = {
  load: () => load<PlayerSession>(PLAYER_KEY),
  save: (session: PlayerSession) => save(PLAYER_KEY, session),
  clear: () => clear(PLAYER_KEY),
};

export const hostSession = {
  load: () => load<HostSession>(HOST_KEY),
  save: (session: HostSession) => save(HOST_KEY, session),
  clear: () => clear(HOST_KEY),
};
