import styles from "./AnswerOptions.module.scss";

const symbols = ["▲", "◆", "●", "■"];

export default function AnswerOptions({
  options,
  large = false,
  buttonsOnly = false,
  selected = null,
  correct,
  locked = false,
  onSelect,
}: {
  options: string[];
  large?: boolean;
  buttonsOnly?: boolean;
  selected?: number | null;
  correct?: number;
  locked?: boolean;
  onSelect?: (index: number) => void;
}) {
  const classes = [
    styles.options,
    large && styles.large,
    buttonsOnly && styles.buttonsOnly,
  ]
    .filter(Boolean)
    .join(" ");

  return (
    <ul className={classes}>
      {options.map((option, index) => (
        <li
          key={option}
          data-option={index + 1}
          data-dimmed={
            correct !== undefined
              ? correct !== index
                ? ""
                : undefined
              : locked && selected !== index
                ? ""
                : undefined
          }
          aria-label={option}
        >
          {onSelect ? (
            <button
              className={styles.button}
              disabled={locked}
              onClick={() => onSelect(index)}
              type="button"
            >
              <span aria-hidden="true">{symbols[index]}</span>
            </button>
          ) : (
            <>
              <span aria-hidden="true">{symbols[index]}</span>
              {!buttonsOnly && option}
            </>
          )}
        </li>
      ))}
    </ul>
  );
}
