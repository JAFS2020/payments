# Interface

A cash register, because everyone already knows how to use one. Each control looks like what it does: a lever cuts, a key gives permission, paper keeps a record.

## Rules

1. **One thing to do at a time.** A white note says what to try next.
2. **Words that a teenager understands.** "Return money", not "process refund".
3. **Say what happened and what to do.** Never only "error".
4. **Undo instead of "Are you sure?".**
5. **Movement explains.** Paper comes out when there is a payment. It stops for people who prefer less motion.

## Tokens

| Name      | Value     | Use                             |
| --------- | --------- | ------------------------------- |
| `--blue`  | `#1d43e0` | Counter and main action         |
| `--case`  | `#ffd02e` | Body of the machine             |
| `--red`   | `#d7202b` | The lever. Danger and attention |
| `--ink`   | `#161616` | Text                            |
| `--dark`  | `#23221d` | Technical panels                |
| `--paper` | `#fffdf5` | Receipts                        |

Archivo for everything that is read, Doto for the screen and Courier Prime for paper. The fonts live in this site, so no other company learns who visits it.

## Quality floor

- Works from 360 px, with touch, mouse or keyboard.
- Checked with axe on the three screens, on desktop and mobile.
- Color never carries the meaning alone: there is always a word.
- Survives the automatic translation of the browser.
