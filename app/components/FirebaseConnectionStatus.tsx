"use client";

import { useEffect, useState } from "react";
import { onValue, ref } from "firebase/database";
import { getFirebaseDatabase } from "../lib/firebase/client";
import styles from "./FirebaseConnectionStatus.module.scss";

type ConnectionStatus = "connecting" | "connected" | "disconnected" | "error";

export default function FirebaseConnectionStatus() {
  const [status, setStatus] = useState<ConnectionStatus>("connecting");
  const [errorMessage, setErrorMessage] = useState("");

  useEffect(() => {
    let unsubscribe: (() => void) | undefined;
    let active = true;

    void Promise.resolve()
      .then(() => {
        if (!active) {
          return;
        }

        const connectedRef = ref(getFirebaseDatabase(), ".info/connected");
        unsubscribe = onValue(
          connectedRef,
          (snapshot) => {
            if (!active) {
              return;
            }

            setStatus(snapshot.val() === true ? "connected" : "disconnected");
            setErrorMessage("");
          },
          (error) => {
            if (!active) {
              return;
            }

            setStatus("error");
            setErrorMessage(error.message);
          },
        );
      })
      .catch((error: unknown) => {
        if (!active) {
          return;
        }

        setStatus("error");
        setErrorMessage(
          error instanceof Error ? error.message : "Okänt Firebase-fel.",
        );
      });

    return () => {
      active = false;
      unsubscribe?.();
    };
  }, []);

  const message = {
    connecting: "Ansluter till Firebase Realtime Database...",
    connected: "Firebase Realtime Database är ansluten.",
    disconnected: "Firebase Realtime Database är frånkopplad.",
    error: `Firebase-fel: ${errorMessage}`,
  }[status];

  return (
    <p
      aria-live="polite"
      className={styles.status}
      data-status={status}
      role="status"
    >
      {message}
    </p>
  );
}
