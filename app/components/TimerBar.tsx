"use client";

import { useEffect, useRef } from "react";
import { onValue, ref } from "firebase/database";
import { getFirebaseDatabase } from "../lib/firebase/client";
import styles from "./TimerBar.module.scss";

export default function TimerBar({
  startedAt,
  endsAt,
}: {
  startedAt: number;
  endsAt: number;
}) {
  const barRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    // Corrects for device clocks that differ from server time.
    let offset = 0;
    const unsubscribe = onValue(
      ref(getFirebaseDatabase(), ".info/serverTimeOffset"),
      (snapshot) => {
        offset = Number(snapshot.val()) || 0;
      },
    );

    let frame = 0;
    const tick = () => {
      const now = Date.now() + offset;
      const fraction = Math.min(
        1,
        Math.max(0, (endsAt - now) / (endsAt - startedAt)),
      );

      if (barRef.current) {
        barRef.current.style.transform = `scaleX(${fraction})`;
        barRef.current.dataset.low = String(fraction < 0.25);
      }

      if (fraction > 0) {
        frame = requestAnimationFrame(tick);
      }
    };
    frame = requestAnimationFrame(tick);

    return () => {
      cancelAnimationFrame(frame);
      unsubscribe();
    };
  }, [startedAt, endsAt]);

  return (
    <div className={styles.track} role="presentation">
      <div className={styles.bar} ref={barRef} />
    </div>
  );
}
