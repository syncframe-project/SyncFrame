#version 440
layout(location = 0) in vec2 qt_TexCoord0;
layout(location = 0) out vec4 fragColor;

layout(std140, binding = 0) uniform buf {
    mat4 qt_Matrix;
    float qt_Opacity;
    float uWidth;
    float uHeight;
    float uRadius;
    vec4 uTintColor;
    vec4 uAccentColor;
    vec4 uUvRect;
    float uBlurRadius;
    float uRefractStrength;
    float uGlassMode;
    float uPad;
};
layout(binding = 1) uniform sampler2D backdropTex;

float roundedBoxSdf(vec2 p, vec2 b, float r) {
    vec2 q = abs(p) - b + vec2(r);
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
}

float hashGrain(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z) - 0.5;
}

void main() {
    vec2 size = max(vec2(uWidth, uHeight), vec2(2.0));
    vec2 px = (qt_TexCoord0 - 0.5) * size;
    float r = min(uRadius, min(size.x, size.y) * 0.5);
    float dist = roundedBoxSdf(px, size * 0.5, r);
    float shapeAlpha = 1.0 - smoothstep(-0.75, 0.75, dist);
    if (shapeAlpha < 0.002) { fragColor = vec4(0.0); return; }

    if (uGlassMode < 0.5) {
        vec3 base = uTintColor.rgb;
        float borderBand = smoothstep(-1.3, -0.2, dist) * shapeAlpha;
        vec3 col = mix(base, mix(base, uAccentColor.rgb, 0.40), borderBand);
        float a = clamp(uTintColor.a, 0.0, 1.0) * shapeAlpha;
        fragColor = vec4(col * a, a) * qt_Opacity;
        return;
    }

    // Map local UV into the dual-pass Gaussian-blurred shared backdrop
    vec2 sharedUv = uUvRect.xy + qt_TexCoord0 * uUvRect.zw;

    // Gentle 5-tap micro-softening to keep corners & gradients 100% buttery-smooth (zero ringing!)
    vec2 microStep = (vec2(max(1.0, uBlurRadius * 0.35)) / size) * uUvRect.zw;
    vec3 bg = texture(backdropTex, clamp(sharedUv, 0.002, 0.998)).rgb * 0.44;
    bg += texture(backdropTex, clamp(sharedUv + vec2( microStep.x,  microStep.y), 0.002, 0.998)).rgb * 0.14;
    bg += texture(backdropTex, clamp(sharedUv + vec2(-microStep.x,  microStep.y), 0.002, 0.998)).rgb * 0.14;
    bg += texture(backdropTex, clamp(sharedUv + vec2( microStep.x, -microStep.y), 0.002, 0.998)).rgb * 0.14;
    bg += texture(backdropTex, clamp(sharedUv + vec2(-microStep.x, -microStep.y), 0.002, 0.998)).rgb * 0.14;

    // Acrylic Vibrancy Preservation: keep neon colors behind the dark glass vivid & glowing (like Win11 Frosty Glass!)
    float lum = dot(bg, vec3(0.299, 0.587, 0.114));
    vec3 vibrantBg = mix(vec3(lum), bg, 1.24);
    vibrantBg = clamp(vibrantBg * 1.08, 0.0, 1.0);

    // Deep smoked obsidian frosted glass blend: dark areas stay rich dark obsidian, bright neon glows softly through!
    float tintStrength = clamp(uTintColor.a, 0.42, 0.78);
    float dynamicTint = mix(tintStrength, tintStrength * 0.78, smoothstep(0.08, 0.65, lum));
    vec3 glass = mix(vibrantBg, uTintColor.rgb, dynamicTint);

    // Subtle frosted acrylic micro-grain (eliminates gradient banding & adds authentic frosted glass texture)
    float grain = hashGrain(px + size * 0.5) * 0.018;
    glass += vec3(grain);

    // Ultra-refined 1px translucent hairline glass border (matches Win11 Frosty Start/Taskbar edge!)
    float hairline = smoothstep(-1.35, -0.25, dist) * shapeAlpha;
    float topSheen = clamp(1.0 - qt_TexCoord0.y * 1.8, 0.0, 1.0);
    vec3 edgeCol = mix(vec3(0.88, 0.93, 1.0), uAccentColor.rgb, 0.14);
    glass += edgeCol * hairline * (0.14 + 0.12 * topSheen);
    glass += vec3(1.0) * topSheen * 0.018;

    float outA = shapeAlpha * 0.985;
    fragColor = vec4(clamp(glass, 0.0, 1.0) * outA, outA) * qt_Opacity;
}
