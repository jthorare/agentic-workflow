import assert from "node:assert/strict";
import { test } from "node:test";

import { attachPlan, mergeProofSection, placeVideos } from "./attach-body.mjs";

const URL_A = "https://github.com/user-attachments/assets/aaaa";
const URL_B = "https://github.com/user-attachments/assets/bbbb";
const IMG = "https://github.com/user-attachments/assets/img1";

const BODY = [
  "| Field | ![main vs PR: field](./field.png) |",
  "| Menu | ![main vs PR: menu](./menu.png) |",
  "",
  "Recording, main:",
  "",
  "./main/main.webm",
  "",
  "Recording, PR:",
  "",
  "./pr/pr.webm",
  "",
].join("\n");

test("attachPlan lists images with their alt text, then videos, in body order", () => {
  assert.deepEqual(attachPlan(BODY), {
    images: ["./field.png#main vs PR: field", "./menu.png#main vs PR: menu"],
    videos: ["./main/main.webm", "./pr/pr.webm"],
  });
});

test("attachPlan lists a file referenced twice once", () => {
  assert.deepEqual(attachPlan("![a](./x.png)\n![b](./x.png)\n").images, ["./x.png#a"]);
});

test("placeVideos moves the appended video urls under their recording lines in attach order", () => {
  const uploaded = `${BODY.replace("./field.png", IMG)}\n${URL_A}\n${URL_B}\n`;
  const placed = placeVideos(uploaded, ["./main/main.webm", "./pr/pr.webm"]);
  assert.deepEqual(placed.urls, [URL_A, URL_B]);
  assert.equal(
    placed.body,
    [
      `| Field | ![main vs PR: field](${IMG}) |`,
      "| Menu | ![main vs PR: menu](./menu.png) |",
      "",
      "Recording, main:",
      "",
      URL_A,
      "",
      "Recording, PR:",
      "",
      URL_B,
      "",
    ].join("\n"),
  );
});

test("placeVideos leaves earlier bare urls alone", () => {
  const placed = placeVideos(`intro\n${URL_A}\n\n./pr/pr.webm\n\n${URL_B}\n`, ["./pr/pr.webm"]);
  assert.equal(placed.body, `intro\n${URL_A}\n\n${URL_B}\n`);
});

test("placeVideos throws when fewer urls were appended than videos attached", () => {
  assert.throws(() => placeVideos(`./a.webm\n./b.webm\n${URL_A}\n`, ["./a.webm", "./b.webm"]), /2 videos/);
});

test("placeVideos throws when a video reference is missing from the body", () => {
  assert.throws(() => placeVideos(`text\n${URL_A}\n`, ["./a.webm"]), /\.\/a\.webm/);
});

const START = "<!-- ui-before-after:start -->";
const END = "<!-- ui-before-after:end -->";

test("mergeProofSection appends the block after the existing text on a first run", () => {
  const existing = "## Summary\n\nChanges the field.\n\n- [ ] checklist\n";
  const merged = mergeProofSection(existing, "![field](./field.png)\n");
  assert.equal(merged, `${existing.trimEnd()}\n\n${START}\n![field](./field.png)\n${END}\n`);
});

test("mergeProofSection uses only the block for an empty description", () => {
  assert.equal(mergeProofSection("", "proof\n"), `${START}\nproof\n${END}\n`);
  assert.equal(mergeProofSection(null, "proof\n"), `${START}\nproof\n${END}\n`);
});

test("mergeProofSection replaces only what sits between the markers on a re-run", () => {
  const before = "intro text\n\n";
  const after = "\n\nfooter notes\n- [x] done\n";
  const existing = `${before}${START}\nOLD PROOF\n${END}${after}`;
  const merged = mergeProofSection(existing, "NEW PROOF\n");
  assert.equal(merged, `${before}${START}\nNEW PROOF\n${END}${after}`);
  assert.equal(mergeProofSection(merged, "NEW PROOF\n"), merged);
});

test("mergeProofSection refuses an unpaired marker instead of guessing", () => {
  assert.throws(() => mergeProofSection(`text\n${START}\nhalf`, "p"), /unpaired/);
  assert.throws(() => mergeProofSection(`${END}\ntext\n${START}`, "p"), /unpaired/);
});

test("mergeProofSection refuses two marker blocks", () => {
  const block = `${START}\nx\n${END}`;
  assert.throws(() => mergeProofSection(`${block}\n${block}`, "p"), /more than one/);
});
