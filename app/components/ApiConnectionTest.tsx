"use client";

import { useState } from "react";
import styles from "./ApiConnectionTest.module.scss";

type ApiTestResponse = {
  message: string;
  serverTimeUtc: string;
};

type TestResult =
  | { status: "success"; response: ApiTestResponse }
  | { status: "error"; message: string }
  | null;

function isApiTestResponse(value: unknown): value is ApiTestResponse {
  return (
    typeof value === "object" &&
    value !== null &&
    "message" in value &&
    typeof value.message === "string" &&
    "serverTimeUtc" in value &&
    typeof value.serverTimeUtc === "string"
  );
}

export default function ApiConnectionTest() {
  const [isLoading, setIsLoading] = useState(false);
  const [result, setResult] = useState<TestResult>(null);

  async function testConnection() {
    setIsLoading(true);
    setResult(null);

    try {
      const apiBaseUrl = process.env.NEXT_PUBLIC_API_BASE_URL?.replace(/\/+$/, "");
      if (!apiBaseUrl) {
        throw new Error("NEXT_PUBLIC_API_BASE_URL är inte konfigurerad.");
      }

      const response = await fetch(`${apiBaseUrl}/api/test`, {
        cache: "no-store",
      });

      if (!response.ok) {
        throw new Error(`API:t svarade med HTTP ${response.status}.`);
      }

      const payload: unknown = await response.json();
      if (!isApiTestResponse(payload)) {
        throw new Error("API:t returnerade ett oväntat svar.");
      }

      setResult({ status: "success", response: payload });
    } catch (error) {
      setResult({
        status: "error",
        message:
          error instanceof Error ? error.message : "API-anropet misslyckades.",
      });
    } finally {
      setIsLoading(false);
    }
  }

  return (
    <div className={styles.test}>
      <button
        className={styles.button}
        disabled={isLoading}
        onClick={testConnection}
        type="button"
      >
        {isLoading ? "Anropar API..." : "Testa API-anslutning"}
      </button>
      <p
        aria-live="polite"
        className={`${styles.result} ${
          result?.status === "success" ? styles.success : ""
        } ${result?.status === "error" ? styles.error : ""}`}
      >
        {result?.status === "success" &&
          `${result.response.message} Servertid: ${new Date(
            result.response.serverTimeUtc,
          ).toLocaleTimeString("sv-SE")}.`}
        {result?.status === "error" && result.message}
      </p>
    </div>
  );
}
