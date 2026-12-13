"use client";

import { useEffect, useRef } from "react";
import { onValue, ref } from "firebase/database";
import { getFirebaseDatabase } from "../lib/firebase/client";
import type { Player, Wheel } from "../lib/useRoom";
import styles from "./SpinWheel.module.scss";

function polar(angle: number, radius: number) {
  const radians = angle * Math.PI / 180;
  return { x: 200 + radius * Math.sin(radians), y: 200 - radius * Math.cos(radians) };
}

export default function SpinWheel({
  wheel,
  players,
  settled,
}: {
  wheel: Wheel;
  players: Player[];
  settled: boolean;
}) {
  const rotor = useRef<SVGGElement>(null);

  useEffect(() => {
    let offset = 0;
    const unsubscribe = onValue(
      ref(getFirebaseDatabase(), ".info/serverTimeOffset"),
      (snapshot) => { offset = Number(snapshot.val()) || 0; },
    );
    let frame = 0;
    const tick = () => {
      const now = Date.now() + offset;
      let angle = Math.max(0, now - wheel.startedAt) * 360 / 1000;
      let complete = false;
      if (wheel.stoppedAt != null && wheel.endsAt != null &&
          wheel.stopAngle != null && wheel.endAngle != null) {
        const progress = settled ? 1 : Math.min(1, Math.max(0,
          (now - wheel.stoppedAt) / (wheel.endsAt - wheel.stoppedAt)));
        angle = wheel.stopAngle + (wheel.endAngle - wheel.stopAngle) * (2 * progress - progress * progress);
        complete = progress === 1;
      }
      rotor.current?.setAttribute("transform", `rotate(${angle} 200 200)`);
      if (!complete) frame = requestAnimationFrame(tick);
    };
    frame = requestAnimationFrame(tick);
    return () => {
      cancelAnimationFrame(frame);
      unsubscribe();
    };
  }, [wheel, settled]);

  const slice = 360 / wheel.candidateIds.length;
  return (
    <div className={styles.wheel}>
      <div className={styles.pointer} aria-hidden="true" />
      <svg viewBox="0 0 400 400" role="img" aria-label="Snurrhjul med motspelarnas namn">
        <g ref={rotor}>
          {wheel.candidateIds.map((id, index) => {
            const start = polar(index * slice, 180);
            const end = polar((index + 1) * slice, 180);
            const middle = (index + 0.5) * slice;
            const label = polar(middle, wheel.candidateIds.length === 1 ? 0 : 110);
            const color = `hsl(${index * 360 / wheel.candidateIds.length} 65% 38%)`;
            const name = players.find((player) => player.id === id)?.name ?? "Spelare";
            return (
              <g key={id}>
                {wheel.candidateIds.length === 1 ? (
                  <circle cx="200" cy="200" r="180" fill={color} />
                ) : (
                  <path
                    d={`M 200 200 L ${start.x} ${start.y} A 180 180 0 ${slice > 180 ? 1 : 0} 1 ${end.x} ${end.y} Z`}
                    fill={color}
                    stroke="white"
                    strokeWidth="2"
                  />
                )}
                <text
                  x={label.x}
                  y={label.y}
                  textAnchor="middle"
                  dominantBaseline="middle"
                  fill="white"
                  fontSize={name.length > 14 ? 12 : 16}
                  fontWeight="700"
                  transform={`rotate(${wheel.candidateIds.length === 1 ? 0 : middle > 90 && middle < 270 ? middle - 180 : middle} ${label.x} ${label.y})`}
                >
                  {name}
                </text>
              </g>
            );
          })}
        </g>
        <circle cx="200" cy="200" r="180" fill="none" stroke="white" strokeWidth="4" />
      </svg>
    </div>
  );
}
