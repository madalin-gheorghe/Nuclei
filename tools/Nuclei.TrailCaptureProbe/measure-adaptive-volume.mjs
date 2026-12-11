import { readFileSync } from 'node:fs';

function readCapture(prefix) {
    const report = JSON.parse(readFileSync(prefix + '.json', 'utf8'));
    const { width, height } = Object.fromEntries(
        Object.entries(report.captureSize).map(([name, value]) => [name.toLowerCase(), value]));
    const raw = readFileSync(prefix + '.rgba32f');
    if (!report.passed || raw.length !== width * height * 16)
        throw new Error('Invalid capture or linear RGBA dimensions: ' + prefix);
    const event = report.events.find(item => item.phase === 'linear-reference');
    if (!event || !event.stateRestored || event.tiled) throw new Error('Missing valid linear capture: ' + prefix);
    const pixels = new Float32Array(raw.buffer, raw.byteOffset, raw.length / 4);
    if (pixels.some(value => !Number.isFinite(value))) throw new Error('Nonfinite linear pixel: ' + prefix);
    return { report, width, height, pixels, projection: event.projection };
}

function requireMatch(a, b, sameField) {
    if (a.width !== b.width || a.height !== b.height || a.projection.length !== 16 || b.projection.length !== 16)
        throw new Error('Capture dimensions or projection layouts differ.');
    const projectionError = Math.max(...a.projection.map((value, i) => Math.abs(value - b.projection[i])));
    if (projectionError > 0.0001) throw new Error('Capture projection differs by ' + projectionError);
    if (sameField && (a.report.densitySha256 !== b.report.densitySha256 ||
        a.report.gradientSha256 !== b.report.gradientSha256))
        throw new Error('Capture input hashes differ.');
    return projectionError;
}

function project(capture, point) {
    const m = capture.projection;
    const field = capture.report.fixture;
    const res = [field.ResX, field.ResY, field.ResZ];
    const source = [field.SourceResX, field.SourceResY, field.SourceResZ];
    const [x, y, z] = point.map((value, i) => value / (res[i] - 1) * (source[i] || res[i]) * field.VoxelSize);
    const w = m[3] * x + m[7] * y + m[11] * z + m[15];
    return [
        (1 + (m[0] * x + m[4] * y + m[8] * z + m[12]) / w) * capture.width / 2,
        (1 - (m[1] * x + m[5] * y + m[9] * z + m[13]) / w) * capture.height / 2
    ];
}

function pixelsInDisk(width, height, x, y, radius) {
    const result = [];
    for (let py = Math.max(0, Math.floor(y - radius)); py < Math.min(height, Math.ceil(y + radius)); py++)
        for (let px = Math.max(0, Math.floor(x - radius)); px < Math.min(width, Math.ceil(x + radius)); px++)
            if ((px + 0.5 - x) ** 2 + (py + 0.5 - y) ** 2 <= radius ** 2) result.push(py * width + px);
    return result;
}

function pixelChain(width, allowed, starts, targets) {
    const endpoints = new Set(targets);
    const visited = new Uint8Array(allowed.length);
    const queue = starts.filter(index => allowed[index]);
    for (const index of queue) visited[index] = 1;
    for (let i = 0; i < queue.length; i++) {
        const index = queue[i];
        if (endpoints.has(index)) return true;
        const x = index % width;
        for (let dy = -1; dy <= 1; dy++) {
            for (let dx = -1; dx <= 1; dx++) {
                if (x + dx < 0 || x + dx >= width) continue;
                const next = index + dy * width + dx;
                if (allowed[next] && !visited[next]) {
                    visited[next] = 1;
                    queue.push(next);
                }
            }
        }
    }
    return false;
}

function bridgeMask(capture, radius) {
    const { width, height } = capture;
    const centerline = capture.report.fixture.BridgeGridPoints?.map(point => project(capture, point));
    if (!centerline?.length) return null;
    const mask = new Uint8Array(width * height);
    const samples = [];
    for (let i = 1; i < centerline.length; i++) {
        const [ax, ay] = centerline[i - 1], [bx, by] = centerline[i];
        const length = Math.hypot(bx - ax, by - ay);
        const subdivisions = Math.max(1, Math.ceil(length * 2));
        for (let j = 0; j < subdivisions; j++) {
            const t = (j + 0.5) / subdivisions;
            const disk = pixelsInDisk(width, height, ax + t * (bx - ax), ay + t * (by - ay), radius);
            samples.push({ disk, length: length / subdivisions });
            for (const pixel of disk) mask[pixel] = 1;
        }
    }
    const first = pixelsInDisk(width, height, ...centerline[0], radius * 2);
    const last = pixelsInDisk(width, height, ...centerline.at(-1), radius * 2);
    for (const pixel of [...first, ...last]) mask[pixel] = 1;
    return { mask, samples, first, last, centerline };
}

function compare(reference, candidate, floor, radius) {
    const projectionError = requireMatch(reference, candidate, true);
    const bridge = bridgeMask(reference, radius);
    const count = reference.width * reference.height;
    const referenceCoverage = new Uint8Array(count);
    const candidateCoverage = new Uint8Array(count);
    let absoluteError = 0, absoluteErrorInVisibleRegion = 0, maxError = 0, visible = 0;
    let referencePixels = 0, candidatePixels = 0, falsePositive = 0;
    let bridgeReference = 0, bridgeFound = 0, bridgeExtra = 0;
    for (let pixel = 0; pixel < count; pixel++) {
        const offset = pixel * 4;
        const refVisible = reference.pixels[offset + 3] > floor;
        const candidateVisible = candidate.pixels[offset + 3] > floor;
        if (refVisible) referencePixels++;
        if (candidateVisible) candidatePixels++;
        if (candidateVisible && !refVisible) falsePositive++;
        if (bridge?.mask[pixel]) {
            if (refVisible) bridgeReference++;
            if (refVisible && candidateVisible) bridgeFound++;
            if (!refVisible && candidateVisible) bridgeExtra++;
            referenceCoverage[pixel] = Number(refVisible);
            candidateCoverage[pixel] = Number(candidateVisible && refVisible);
        }
        if (refVisible || candidateVisible) visible++;
        for (let channel = 0; channel < 4; channel++) {
            const error = Math.abs(reference.pixels[offset + channel] - candidate.pixels[offset + channel]);
            absoluteError += error;
            if (refVisible || candidateVisible) absoluteErrorInVisibleRegion += error;
            maxError = Math.max(maxError, error);
        }
    }
    const result = {
        projectionError, referencePixels, candidatePixels, falsePositive,
        meanAbsoluteRgba: absoluteError / (count * 4),
        visibleMeanAbsoluteRgba: visible ? absoluteErrorInVisibleRegion / (visible * 4) : 0,
        maximumAbsoluteRgba: maxError
    };
    if (bridge) {
        let run = 0, longestMissingRunPixels = 0;
        for (const sample of bridge.samples) {
            if (sample.disk.some(index => referenceCoverage[index]) && !sample.disk.some(index => candidateCoverage[index])) {
                run += sample.length;
                longestMissingRunPixels = Math.max(longestMissingRunPixels, run);
            } else {
                run = 0;
            }
        }
        result.bridge = {
            referencePixels: bridgeReference, recoveredPixels: bridgeFound,
            recoveredFraction: bridgeReference ? bridgeFound / bridgeReference : null,
            falsePositivePixels: bridgeExtra, longestMissingRunPixels,
            referenceConnected: pixelChain(reference.width, referenceCoverage, bridge.first, bridge.last),
            candidateConnectedWithinReference: pixelChain(reference.width, candidateCoverage, bridge.first, bridge.last),
            projectedCenterline: bridge.centerline
        };
    }
    return result;
}

function temporalError(reference, candidate, previousReference, previousCandidate, floor) {
    requireMatch(previousReference, previousCandidate, true);
    if (reference.width !== previousReference.width || reference.height !== previousReference.height)
        throw new Error('Temporal comparison requires the same capture dimensions.');
    let error = 0, visibleError = 0, visible = 0, maxError = 0;
    for (let offset = 0; offset < reference.pixels.length; offset += 4) {
        const present = [reference, candidate, previousReference, previousCandidate]
            .some(capture => capture.pixels[offset + 3] > floor);
        if (present) visible++;
        for (let channel = 0; channel < 4; channel++) {
            const index = offset + channel;
            const difference = Math.abs((candidate.pixels[index] - previousCandidate.pixels[index]) -
                (reference.pixels[index] - previousReference.pixels[index]));
            error += difference;
            if (present) visibleError += difference;
            maxError = Math.max(maxError, difference);
        }
    }
    return { meanAbsoluteRgba: error / reference.pixels.length,
        visibleMeanAbsoluteRgba: visible ? visibleError / (visible * 4) : 0, maximumAbsoluteRgba: maxError };
}

const [referencePrefix, candidatePrefix, floorText, radiusText, previousReferencePrefix, previousCandidatePrefix] = process.argv.slice(2);
if (!referencePrefix || !candidatePrefix || floorText == null ||
    Boolean(previousReferencePrefix) !== Boolean(previousCandidatePrefix))
    throw new Error('Usage: node measure-adaptive-volume.mjs REF CAND ALPHA_FLOOR [MASK_RADIUS [PREV_REF PREV_CAND]]');
const floor = Number(floorText), radius = Number(radiusText ?? 1.5);
if (!Number.isFinite(floor) || floor < 0 || floor > 1 || !Number.isFinite(radius) || radius <= 0)
    throw new Error('Invalid alpha floor or mask radius.');
const reference = readCapture(referencePrefix), candidate = readCapture(candidatePrefix);
const result = compare(reference, candidate, floor, radius);
if (previousReferencePrefix) {
    result.temporal = temporalError(reference, candidate, readCapture(previousReferencePrefix),
        readCapture(previousCandidatePrefix), floor);
}
console.log(JSON.stringify({ reference: referencePrefix, candidate: candidatePrefix, alphaFloor: floor,
    maskRadiusPixels: radius, ...result }, null, 2));
