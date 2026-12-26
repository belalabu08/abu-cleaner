/// Der Lichtraum hinter der ganzen App. Wird beim Start übersetzt, weil das Bauen ohne Xcode auskommen soll.
/// Koordinaten in Punkten, oben links beginnend. `n` ist überall der Anteil Nacht: 1 in der Seitenleiste, 0 im Tag. `pane` ist dasselbe für die Bühne.
let lightShader = """
#include <metal_stdlib>
using namespace metal;

/// Je Gefäß: Ort und halbe Größe, dann sichtbar, offen, Zahl der Schichten, Unruhe. Je Schicht: oben, unten, hell, Art und die Farbe.
struct Light { float4 room, shore, pointer, pulse, core, extra, words, stage, box[2], form[2], beam, layer[2][28]; };
struct Corner { float4 at [[position]]; };

vertex Corner lightCorner(uint i [[vertex_id]]) {
    float2 p = float2((i << 1) & 2, i & 2);
    return { float4(p * 2 - 1, 0, 1) };
}

static float hash(float2 p) { p = fract(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
static float noise(float2 p) {
    float2 i = floor(p), f = p - i; f = f * f * f * (f * (f * 6 - 15) + 10);
    return mix(mix(hash(i), hash(i + float2(1, 0)), f.x), mix(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
}
static float cloud(float2 p) {
    float sum = 0, size = 0.55;
    for (int i = 0; i < 3; i++) { sum += noise(p) * size; p = float2x2(1.6, 1.2, -1.2, 1.6) * p + 3.7; size *= 0.45; }
    return sum;
}
static float merge(float a, float b, float k) { float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * 0.25; }
static float3 rgb(uint v) { return float3(v >> 16 & 255, v >> 8 & 255, v & 255) / 255; }
/// Begrenzt die Helligkeit, damit Schrift davor zu jedem Zeitpunkt lesbar bleibt.
static float3 calm(float3 c, float limit) {
    float l = dot(c, float3(0.2126, 0.7152, 0.0722));
    return c * min(1.0, (limit + max(l - limit, 0.0) * 0.12) / max(l, 0.001));
}
/// Einzelne Lichtpunkte, jeder mit eigenem Takt.
static float stars(float2 p, float cell, float time, float density) {
    float2 id = floor(p / cell), at = p - (id + 0.5) * cell;
    float seed = hash(id + 7.1);
    if (seed > density) return 0;
    float2 shift = (float2(hash(id + 1.3), hash(id + 9.7)) - 0.5) * cell * 0.7;
    float size = 0.55 + 0.75 * hash(id + 4.4);
    return exp(-dot(at - shift, at - shift) / (size * size)) * (0.55 + 0.45 * sin(time * (0.5 + seed * 9) + seed * 90));
}

/// Abstand zum Rand eines Gefäßes, innen negativ.
static float glassEdge(float2 p, float4 box) {
    float r = min(16.0, min(box.z, box.w)); float2 inset = abs(p - box.xy) - (box.zw - r);
    return length(max(inset, 0.0)) + min(max(inset.x, inset.y), 0.0) - r;
}
/// Der Lichtspeicher: ein Glasgefäß, in dem Licht wie Wasser steht. Alle Schichten schwingen gemeinsam, deshalb stimmt ihre Dicke immer.
static float3 vessel(float2 p, float4 box, float4 form, constant float4 *layer, float time, float near) {
    float2 q = p - box.xy; float height = 2 * box.w, y = q.y + box.w, open = form.y, unrest = form.w; int count = int(form.z);
    float reach = 12 + 14 * unrest, hold = smoothstep(0.0, reach, height - y) * mix(smoothstep(0.0, reach, y), 1.0, open);
    float wave = (sin(p.x * 0.052 + time * 1.25) + 0.55 * sin(p.x * 0.097 - time * 0.9 + 1.7) + 0.3 * sin(p.x * 0.019 + time * 0.5)) * (1.3 + 0.9 * near + 3.4 * unrest) * hold;
    float at = y - wave, top = count > 0 ? layer[0].x * height : height;

    // Freier Platz: Nachthimmel
    float3 c = mix(rgb(0x090B28), rgb(0x20256B), smoothstep(0.0, 1.0, y / height));
    c += rgb(0xDDE4FF) * stars(p + 11.0, 23, time, 0.42) * 0.75 * open;
    float sunSize = clamp(min(box.z, box.w) * 0.22, 9.0, 18.0), full = open * smoothstep(0.12, 0.04, top / height);
    float2 toSun = float2(q.x, y - top - 1.5 * sin(time * 0.8)); float away = length(toSun);
    float3 warm = mix(rgb(0xFFB56B), rgb(0xFF6A4A), full);
    c += open * (rgb(0x6C78FF) * exp(-max(top - y, 0.0) / 44) * 0.34 + warm * exp(-away / (sunSize * 1.7)) * 0.85);
    c = mix(c, mix(rgb(0xFFF6E2), rgb(0xFFD9C2), full), open * smoothstep(0.8, -0.8, away - sunSize) * step(at, top));

    // Belegt: Schichten aus Licht, durch die weiche Schlieren ziehen
    float2 drift = float2(p.x * 0.011 + time * 0.03, at * 0.017 - time * 0.02); drift += 0.9 * float2(noise(drift * 1.7 + 4), noise(drift * 1.7 - time * 0.05));
    float silk = pow(1 - abs(2 * fract(cloud(drift) * 1.7) - 1), 2.0);
    for (int i = 0; i < count; i++) {
        float4 span = layer[2 * i]; float a = span.x * height, b = span.y * height, thick = b - a;
        if (thick < 0.05) continue;
        float seam = min(0.9, thick * 0.16), inside = smoothstep(a + seam - 0.7, a + seam + 0.7, at) * (1 - smoothstep(b - seam - 0.7, b - seam + 0.7, at));
        float depth = clamp((at - a) / thick, 0.0, 1.0);
        float3 body = span.w > 1.5 ? mix(rgb(0xFFD79E), rgb(0xF0956A), depth) : span.w > 0.5 ? mix(rgb(0x6F7CF6), rgb(0x27AFB4), depth) : layer[2 * i + 1].xyz;
        body *= 1.02 - 0.2 * depth;
        // Oben fängt jede Schicht das Licht ein
        body += (0.35 * body + 0.12) * exp(-max(at - a - seam, 0.0) / 9) * smoothstep(8.0, 30.0, thick);
        body += float3(1) * exp(-max(at - a - seam, 0.0) / 1.5) * 0.26 * smoothstep(2.0, 8.0, thick);
        body *= 0.95 + 0.11 * silk;
        body = mix(body * 0.5 + rgb(0x14173F) * 0.3, body, span.z);
        c = mix(c, body, inside);
        // Der Ausschnitt, um den es gerade geht, strahlt über seinen Rand
        if (span.w > 1.5) c += (1 - inside) * rgb(0xFFC98A) * exp(-max(max(a - at, at - b), 0.0) / 7) * 0.34;
    }
    // Spiegelung der Sonne und heller Wasserspiegel
    float under = max(at - top, 0.0), path = exp(-pow(q.x / (sunSize * (0.75 + under * 0.012)), 2)) * exp(-under / 52) * smoothstep(-0.5, 1.5, at - top);
    c += open * warm * path * (0.2 + 0.55 * smoothstep(0.45, 0.8, noise(float2(p.x * 0.05, at * 0.3 - time * 1.1))));
    c += open * (count > 0 ? 1.0 : 0.0) * mix(rgb(0xBFD0FF), warm, exp(-abs(q.x) / (sunSize * 2))) * exp(-abs(at - top) / 1.3) * 0.75;

    // Glas
    float d = glassEdge(p, box), light = smoothstep(box.w, -box.w, q.y);
    c += rgb(0xC9D2FF) * (exp(-abs(d + 1) / 1.0) * (0.22 + 0.4 * light) + exp(d / 9) * 0.07);
    return c + float3(1) * exp(-pow((q.x + box.z - 9) / 2.6, 2)) * smoothstep(box.w - 12, box.w - 34, abs(q.y)) * 0.075;
}

fragment float4 lightRoom(Corner in [[stage_in]], constant Light &u [[buffer(0)]]) {
    float2 size = u.room.xy, p = in.at.xy / u.pointer.w;
    float time = u.room.z, dark = u.room.w, energy = u.shore.w;
    float edge = u.shore.x, shown = u.shore.y, sun = u.shore.z;

    // Lichtwelle vom angeklickten Bereich aus
    float age = u.pulse.z, away = distance(p, u.pulse.xy), front = age * 1250;
    float wave = u.pulse.w * exp(-pow((away - front) / 110, 2)) * exp(-age * 2.6);
    float swell = u.pulse.w * exp(-pow((abs(p.y - u.pulse.y) - age * 520) / 80, 2)) * exp(-age * 3.2);

    // Horizont: Seitenleiste und Scheibe um den Lichtkern verschmelzen wie Flüssigkeit
    float sway = 6 * sin(p.y * 0.0105 + time * 0.32) + 4 * sin(p.y * 0.021 - time * 0.47);
    float d = p.x - edge - sway - 15 * swell - 9 * exp(-pow((p.y - sun) / 58, 2));
    float2 toCore = p - u.core.xy; float reach = length(toCore), angle = atan2(toCore.y, toCore.x);
    float disc = u.extra.x;
    float round = reach - disc - 1.6 * sin(angle * 2 + time * 0.7) - 1.1 * sin(angle * 3 - time * 0.9);
    float isDisc = disc > 1 ? smoothstep(60.0, 0.0, round - d) : 0;
    if (disc > 1) d = merge(d, round, 46);
    float soft = mix(62.0, 13.0, isDisc);
    // Zur Schrift in der Leiste hin steiler, in den Tag hinein lang auslaufend
    float n = smoothstep(soft * 1.05, -soft * mix(0.52, 1.0, isDisc), d);
    // Bühne: ein Fenster in die Nacht mit klarem Rand. Leiste und Titel bleiben dadurch immer an ihrem Platz.
    float2 inset = abs(p - u.stage.xy) - (u.stage.zw - 26);
    float box = length(max(inset, 0.0)) + min(max(inset.x, inset.y), 0.0) - 26;
    float pane = shown * smoothstep(0.7, -0.7, box);

    // Schleier, die sich langsam falten
    float2 q = p / 470;
    float2 bend = float2(cloud(q + float2(time * 0.021, 3)), cloud(q + float2(8, -time * 0.018)));
    float fold = cloud(q * 1.15 + 2.1 * bend + time * 0.014);
    float silk = pow(1 - abs(2 * fract(fold * 2.2 + bend.x) - 1), 2.6);
    float shade = pow(abs(2 * fract(fold * 2.2 + bend.x + 0.2) - 1), 3);

    float near = u.pointer.z * exp(-dot(p - u.pointer.xy, p - u.pointer.xy) / 42000);
    float dawn = exp(-pow((p.y - sun) / 150, 2) - pow((p.x - edge) / 230, 2));

    // Nacht
    float3 night = mix(rgb(0x22268A), rgb(0x0B0C2E), smoothstep(-0.05, 0.9, p.y / size.y * 0.75 + p.x / size.x * 0.35));
    night = mix(night, night * 0.62, dark * 0.75);
    night += rgb(0x5B62FF) * smoothstep(0.42, 0.86, fold) * 0.62;
    night += rgb(0x18C8C0) * smoothstep(0.46, 0.8, bend.y) * smoothstep(0.3, 0.7, fold) * 0.36;
    night += rgb(0x9A4DFF) * smoothstep(0.5, 0.82, bend.x) * 0.26;
    night += rgb(0x9FB0FF) * silk * 0.055;
    night += rgb(0x6C78FF) * near * 0.2;

    // Umlaufbahnen und Strahlen um den Lichtkern
    float on = u.core.w * smoothstep(edge + 18, edge + 44, p.x), scale = max(u.core.z, 1.0), r = reach / scale; float3 spark = 0;
    if (on > 0.01) {
        float glow = exp(-r * 1.05) * (1 - 0.72 * isDisc); float2 way = toCore / max(reach, 0.001);
        night += on * (rgb(0xFFB56B) * exp(-r * 1.9) * 0.75 + rgb(0x7A6BFF) * glow * 0.75 + rgb(0x2AD8CF) * exp(-r * 0.62) * 0.12);
        float rays = noise(way * 3.4 + time * 0.09) * noise(way * 8.1 - time * 0.07);
        night += on * mix(rgb(0xB4ACFF), rgb(0x6E66FF), isDisc) * smoothstep(0.18, 0.75, rays) * exp(-r * 0.55) * (0.28 + 0.35 * energy) * (1 - 0.35 * isDisc);
        for (int i = 0; i < 4; i++) {
            float tilt = -0.42 + 0.17 * i, c = cos(tilt), s = sin(tilt);
            float2 o = float2x2(c, -s, s, c) * toCore; o.y *= 2.5 - 0.16 * i;
            float radius = scale * (2.55 + 0.95 * i), off = abs(length(o) - radius);
            float turn = atan2(o.y, o.x) - time * (0.34 - 0.05 * i) * (1 + 2.2 * energy) - i * 1.9;
            float lap = fract(-turn / 6.28318), tail = pow(lap, 7.0) * smoothstep(1.0, 0.985, lap);
            night += on * rgb(0x9DB0FF) * exp(-off * 0.9) * 0.13;
            spark += on * mix(rgb(0x59E8DC), rgb(0xFFE2B0), tail) * exp(-off * (0.75 - 0.35 * tail)) * tail * 0.95;
        }
        float depth = log(r + 0.25), twist = 1.5 * depth + time * 0.35;
        float2 spun = float2x2(cos(twist), -sin(twist), sin(twist), cos(twist)) * way;
        float flow = noise(spun * 5.5 + (depth * 2.4 + time * 1.5) * float2(0.8, 0.6)) * 0.65 + noise(spun * 13 + (depth * 3.4 + time * 2.4) * float2(0.6, 0.8)) * 0.35;
        night += on * energy * mix(rgb(0x6A78FF), rgb(0x3FE6D8), noise(spun * 2 + time * 0.4)) * smoothstep(0.42, 0.9, flow) * exp(-r * 0.4) * 0.55;
        night += on * u.extra.y * rgb(0xFFE4BE) * exp(-pow((r - u.extra.z * 7) / 0.8, 2)) * exp(-u.extra.z * 2.2) * 0.55 * smoothstep(0.0, 0.15, u.extra.z);
    }
    // Lichtspeicher auf der Bühne: Rundherum steht Schrift, dort bleibt es ruhig
    float sea = max(u.form[0].x, u.form[1].x) * pane;
    for (int k = 0; k < 2; k++) if (u.form[k].x > 0.01) night += rgb(0x6A74FF) * exp(-max(glassEdge(p, u.box[k]), 0.0) / 16) * 0.2 * u.form[k].x;
    // Neben oder unter dem Kern, oben auf der Bühne und in der Leiste steht Schrift
    float2 side = toCore / scale;
    float beside = on * u.words.x * smoothstep(0.6, 2.3, side.x) * smoothstep(5.0, 1.6, abs(side.y));
    float below = on * u.words.y * smoothstep(0.7, 1.5, side.y) * smoothstep(3.4, 1.2, abs(side.x));
    float strip = smoothstep(edge + 190, edge - 50, p.x), above = shown * u.words.y * smoothstep(66.0, 38.0, p.y - u.stage.y + u.stage.w), text = max(max(max(strip, above), max(beside, below)), sea);
    float open = (1 - sea) * on * exp(-pow(max(r - 1.0, 0.0) / 0.9, 2)) * (1 - max(max(below, above), beside * 0.8));
    night = mix(calm(night, mix(mix(0.34, 0.215, text), 0.15, sea)), night, open * (1 - smoothstep(edge + 60, edge - 50, p.x)));
    night += spark * (1 - 0.86 * text);
    float dust = stars(p + float2(time * 1.6, 0), 34, time, 0.34) * 0.75 + stars(p * 1.0 - float2(time * 0.7, time * 0.4), 61, time * 0.7, 0.4);
    night += rgb(0xDDE4FF) * dust * (0.42 + 0.6 * near) * (1 - 0.6 * text) * (1 - 0.45 * sea);
    if (sea > 0.01) {
        // Der Lichtkegel öffnet einen Ausschnitt des ganzen Speichers zu seinen Schichten
        float left = u.box[0].x + u.box[0].z, right = u.box[1].x - u.box[1].z, t = (p.x - left) / max(right - left, 1.0);
        if (u.beam.z > 0.01 && t > 0 && t < 1) {
            float e = t * t * (3 - 2 * t), y0 = mix(u.beam.x, u.box[1].y - u.box[1].w + 10, e), y1 = mix(u.beam.y, u.box[1].y + u.box[1].w - 10, e);
            float ray = smoothstep(y0 - 1.0, y0 + 1.0, p.y) * smoothstep(y1 + 1.0, y1 - 1.0, p.y), across = (p.y - y0) / max(y1 - y0, 1.0);
            float dusty = 0.75 + 0.5 * noise(float2(p.x * 0.03 - time * 0.5, across * 7));
            night += u.beam.z * rgb(0xFFC98A) * ray * dusty * mix(0.62, 0.13, sqrt(t));
        }
        for (int k = 0; k < 2; k++) if (u.form[k].x > 0.01) {
            float cover = smoothstep(0.7, -0.7, glassEdge(p, u.box[k])) * u.form[k].x;
            if (cover > 0.001) night = mix(night, vessel(p, u.box[k], u.form[k], u.layer[k], time, near), cover);
        }
    }

    // Tag: Seide aus Perlmutt
    float3 day = rgb(0xEEF0FE);
    day = mix(day, rgb(0xC3C9FF), smoothstep(0.36, 0.74, fold) * 0.5);
    day = mix(day, rgb(0xB2EEEA), smoothstep(0.44, 0.76, bend.y) * 0.44);
    day = mix(day, rgb(0xFFD5BD), smoothstep(0.47, 0.76, bend.x) * 0.42);
    day = mix(day, float3(1), silk * 0.72);
    day -= rgb(0x4A46A0) * shade * 0.06 * float3(0.62, 0.62, 0.25);
    day = mix(day, float3(1), near * 0.4);

    // Tiefe Nacht statt Tag im dunklen Erscheinungsbild
    float3 deep = mix(rgb(0x0C0E2A), rgb(0x05060F), smoothstep(0.0, 1.0, p.y / size.y));
    deep += rgb(0x4048E8) * smoothstep(0.34, 0.86, fold) * 0.22;
    deep += rgb(0x0FA59E) * smoothstep(0.42, 0.84, bend.y) * 0.19;
    deep += rgb(0x8A35D8) * smoothstep(0.44, 0.84, bend.x) * 0.17;
    deep += rgb(0xAAB6FF) * silk * 0.085;
    deep = calm(deep, 0.2);
    deep += rgb(0xDDE4FF) * dust * (0.25 + 0.8 * near) + rgb(0x5B66FF) * near * 0.12;

    // Streulicht am Horizont
    float outside = exp(-max(d, 0.0) / 105), inside = exp(-abs(d) / 52);
    float3 warm = mix(rgb(0xA9A6FF), rgb(0xFFBE94), dawn);
    day = mix(day, mix(rgb(0xBDBBFF), rgb(0xFFD0B4), dawn), outside * (0.6 + 0.2 * dawn));
    deep += mix(rgb(0x4C4FE0), rgb(0xC8743E), dawn * 0.8) * outside * (0.34 + 0.14 * dawn);
    night += mix(rgb(0x4A55F0), rgb(0x8A62E8), dawn) * inside * mix(0.4, 0.12, isDisc);

    float3 light = mix(day, deep, dark), color;
    // Die Bühne wirft Licht auf ihre Umgebung
    light = mix(light, mix(rgb(0xB9B8FF), rgb(0x3C43C8), dark), shown * exp(-max(box, 0.0) / 26) * mix(0.42, 0.3, dark));
    color = mix(light, night, n);
    float middle = 4 * n * (1 - n);
    color = mix(color, mix(warm, mix(rgb(0x5A60F2), rgb(0xE08A55), dawn), dark), middle * mix(0.62, 0.34, dark));
    float line = exp(-abs(d) / 5) * mix(0.1, 0.4, isDisc) + exp(-abs(d) / 26) * mix(0.34, 0.2, isDisc);
    color += mix(rgb(0x8FA0FF), rgb(0xFFE3C2), dawn) * line * (0.16 + 0.75 * dawn + 0.9 * swell + 0.35 * isDisc);
    color = mix(color, night, pane);
    float rim = shown * exp(-abs(box + 1) / 1.1), upper = smoothstep(u.stage.w, -u.stage.w, p.y - u.stage.y);
    color += rgb(0xAEB8FF) * (rim * (0.16 + 0.34 * upper) + pane * exp(min(box, 0.0) / 16) * 0.1);
    color += mix(mix(float3(0.10, 0.08, 0.02), rgb(0x5BE3E0) * 0.32, dark), rgb(0x7FE9E4) * 0.4, max(n, pane)) * wave;

    color += (hash(in.at.xy + fract(time) * 61) - 0.5) * 2.2 / 255;
    return float4(saturate(color), 1);
}
"""
