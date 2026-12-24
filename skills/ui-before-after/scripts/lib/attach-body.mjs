const IMAGE_REF = /!\[([^\]]*)\]\((\.\/[^)\s]+\.png)\)/g;
const VIDEO_LINE = /^\.\/\S+\.webm$/;
const BARE_UPLOAD_URL = /^https:\/\/github\.com\/user-attachments\/assets\/\S+$/;

export const PROOF_START = "<!-- ui-before-after:start -->";
export const PROOF_END = "<!-- ui-before-after:end -->";

/**
 * Puts the proof section into a PR description between marker comments, leaving every other line as it was.
 * A first run appends the block after the existing text; a later run replaces only what sits between the markers.
 * Throws when the description holds one marker without the other: guessing would eat or duplicate text.
 */
export const mergeProofSection = (existingBody, proofBody) => {
  const block = `${PROOF_START}\n${proofBody.trimEnd()}\n${PROOF_END}`;
  const existing = existingBody ?? "";
  const start = existing.indexOf(PROOF_START);
  const end = existing.indexOf(PROOF_END);
  if (existing.split(PROOF_START).length > 2 || existing.split(PROOF_END).length > 2) {
    throw new Error(`the PR description has more than one ${PROOF_START} block; keep one by hand`);
  }
  if (start === -1 && end === -1) {
    return existing.trim() === "" ? `${block}\n` : `${existing.trimEnd()}\n\n${block}\n`;
  }
  if (start === -1 || end === -1 || end < start) {
    throw new Error(`the PR description has an unpaired ${PROOF_START} / ${PROOF_END} marker; fix it by hand`);
  }
  return `${existing.slice(0, start)}${block}${existing.slice(end + PROOF_END.length)}`;
};

/** The `--attach` values a body.md needs: images as `path#alt`, videos as bare paths, each once. */
export const attachPlan = (body) => {
  const images = new Map();
  for (const [, alt, path] of body.matchAll(IMAGE_REF)) if (!images.has(path)) images.set(path, alt);
  const videos = [...new Set(body.split("\n").map((line) => line.trim()).filter((line) => VIDEO_LINE.test(line)))];
  return { images: [...images].map(([path, alt]) => `${path}#${alt}`), videos };
};

/**
 * `gh pr edit --attach` rewrites image refs but appends each video's url at the end of the body in
 * attach order. Moves those urls onto the lines that name the videos.
 */
export const placeVideos = (uploadedBody, videoRefs) => {
  const lines = uploadedBody.split("\n");
  const bare = lines.flatMap((line, index) => (BARE_UPLOAD_URL.test(line) ? [index] : []));
  if (bare.length < videoRefs.length) {
    throw new Error(`attached ${videoRefs.length} videos but only ${bare.length} urls were appended`);
  }
  const appended = new Set(bare.slice(bare.length - videoRefs.length));
  const urls = [...appended].map((index) => lines[index]);
  const kept = lines.filter((_, index) => !appended.has(index));
  videoRefs.forEach((ref, i) => {
    const at = kept.findIndex((line) => line.trim() === ref);
    if (at === -1) throw new Error(`${ref} is not in the body`);
    kept[at] = urls[i];
  });
  while (kept.length > 0 && kept[kept.length - 1] === "") kept.pop();
  return { body: `${kept.join("\n")}\n`, urls };
};
