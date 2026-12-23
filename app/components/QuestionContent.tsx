"use client";

import { useEffect, useRef, useState } from "react";
import Image from "next/image";
import type { Question, Reveal } from "../lib/useRoom";
import AnswerOptions from "./AnswerOptions";
import styles from "./QuestionContent.module.scss";

function QuestionAudio({ src, autoplay }: { src: string; autoplay: boolean }) {
  const audio = useRef<HTMLAudioElement>(null);
  const [notice, setNotice] = useState("");
  useEffect(() => {
    let active = true;
    if (autoplay) void audio.current?.play().catch(() => {
      if (active) setNotice("Tryck på Spela på TV:n för att starta ljudet.");
    });
    return () => { active = false; };
  }, [src, autoplay]);
  return (
    <div>
      <audio ref={audio} src={src} controls preload="auto"
        onPlay={() => setNotice("")}
        onError={() => setNotice("Ljudet kunde inte laddas. Kontrollera ljudfilen.")} />
      {notice && <p role="status">{notice}</p>}
    </div>
  );
}

export default function QuestionContent({ question, reveal }: { question: Question; reveal?: Reveal }) {
  const [imageError, setImageError] = useState(false);
  if (question.kind === "Text") {
    return reveal?.correctAnswer
      ? <p className={styles.textAnswer}>Rätt svar: {reveal.correctAnswer}</p>
      : null;
  }

  return (
    <>
      {question.kind === "Image" && question.mediaUrl && (
        <>
          <Image className={styles.image} src={question.mediaUrl} alt="Bild till frågan"
            width={480} height={280} unoptimized loading="eager" onError={() => setImageError(true)} />
          {imageError && <p role="alert">Bilden kunde inte laddas. Kontrollera bildfilen.</p>}
        </>
      )}
      {question.kind === "Audio" && question.mediaUrl && (
        <QuestionAudio src={question.mediaUrl} autoplay={!reveal} />
      )}
      {question.kind === "Number" ? (
        reveal ? <p className={styles.number}>Rätt tal: {reveal.correctNumber}</p>
          : <p>Skriv din gissning på mobilen. Närmast vinner!</p>
      ) : question.kind === "Sort" && reveal?.correctOrder ? (
        <ol className={styles.order}>
          {reveal.correctOrder.map((index) => <li key={index}>{question.options[index]}</li>)}
        </ol>
      ) : (
        <AnswerOptions large options={question.options} correct={reveal?.correctIndex} />
      )}
    </>
  );
}
