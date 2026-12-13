export const gameModes = [
  { mode: "Mixed", title: "Blandad match" },
  { mode: "Standard", title: "Vanligt quiz" },
  { mode: "FastestFirst", title: "Snabbast först" },
  { mode: "PointThief", title: "Poängtjuven" },
  { mode: "DoubleOrNothing", title: "Dubbelt eller inget" },
  { mode: "Final", title: "Slutrunda" },
  { mode: "Elimination", title: "Utslagning" },
  { mode: "Sort", title: "Sortera" },
  { mode: "Number", title: "Gissa siffran" },
  { mode: "Image", title: "Bildfrågor" },
  { mode: "Audio", title: "Ljudfrågor" },
] as const;

export type GameMode = (typeof gameModes)[number]["mode"];
export type RoundType = Exclude<GameMode, "Mixed">;
export type Round = {
  index: number;
  type: RoundType;
  firstQuestionIndex: number;
  questionCount: number;
};

export const roundDetails: Record<RoundType, { title: string; rules: string }> = {
  Standard: {
    title: "Vanligt quiz",
    rules: "Rätt svar ger 500–1000 poäng. Ju snabbare du svarar, desto fler poäng!",
  },
  FastestFirst: {
    title: "Snabbast först",
    rules: "Först med rätt svar får 1000 poäng. Övriga rätta svar ger 500. Fel svar ger 0.",
  },
  PointThief: {
    title: "Poängtjuven",
    rules: "Rätt svar ger vanliga poäng. Snabbast med rätt svar får stoppa hjulet och stjäla upp till 500 poäng från en motspelare!",
  },
  DoubleOrNothing: {
    title: "Dubbelt eller inget",
    rules: "Snabbast med rätt svar får välja en egen bonusfråga. Rätt bonus ger dubbla frågevinsten; fel eller inget svar tar bort den. Tidigare poäng är säkra!",
  },
  Final: {
    title: "Slutrunda",
    rules: "Se kategorin och satsa dina poäng innan frågan visas. Rätt svar ger tillbaka dubbla insatsen; fel eller inget svar förlorar den. Satsningarna är hemliga!",
  },
  Elimination: {
    title: "Utslagning",
    rules: "Alla har två liv. Fel eller inget svar kostar ett liv. Sist kvar vinner 1000 bonuspoäng. Överlevande delar rundvinsten om frågorna tar slut.",
  },
  Sort: {
    title: "Sortera",
    rules: "Tryck på symbolerna på mobilen i rätt ordning. Helt rätt ordning ger 500–1000 poäng!",
  },
  Number: {
    title: "Gissa siffran",
    rules: "Skriv din gissning på mobilen. Närmast rätt tal får 1000 poäng. Lika nära delar förstaplatsen!",
  },
  Image: {
    title: "Bildfrågor",
    rules: "Titta på bilden på TV:n och välj rätt svar på mobilen. Snabbt rätt svar ger fler poäng!",
  },
  Audio: {
    title: "Ljudfrågor",
    rules: "Lyssna på TV:n och välj rätt svar på mobilen. Om ljudet inte startar, tryck på Spela på TV:n.",
  },
};
