#version 440
layout(location = 0) in vec2 qt_TexCoord0;
layout(location = 0) out vec4 fragColor;

layout(std140, binding = 0) uniform buf {
    mat4 qt_Matrix;
    float qt_Opacity;
    float uWidth;
    float uHeight;
    float uRadius;
    vec4 uPrimaryColor;
    vec4 uSecondaryColor;
    vec4 uMouseInfo;
    vec4 uRippleInfo;
    float uIsGlass;
    float uPad1;
    float uPad2;
    float uPad3;
};

float roundedBoxSdf(vec2 p, vec2 b, float r) {
    vec2 q = abs(p) - b + vec2(r);
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
}

void main() {
    vec2 size = max(vec2(uWidth, uHeight), vec2(2.0));
    vec2 px = (qt_TexCoord0 - 0.5) * size;
    float r = min(uRadius, min(size.x, size.y) * 0.5);
    float dist = roundedBoxSdf(px, size * 0.5, r);

    float shapeAlpha = 1.0 - smoothstep(-0.75, 0.75, dist);
    if (shapeAlpha < 0.002) { fragColor = vec4(0.0); return; }

    float hoverAmt = clamp(uMouseInfo.z, 0.0, 1.0);
    float pressAmt = clamp(uMouseInfo.w, 0.0, 1.0);
    float isActive = clamp(uRippleInfo.w, 0.0, 1.0);

    vec3 pCol = uPrimaryColor.rgb;
    vec3 sCol = uSecondaryColor.rgb;
    vec3 gradCol = mix(pCol, sCol, clamp(qt_TexCoord0.x, 0.0, 1.0));

    vec3 baseCol = mix(vec3(1.0), gradCol, isActive * 0.85);
    float baseAlpha = mix(0.055, (uIsGlass > 0.5 ? 0.28 : 0.34), isActive);

    vec2 mousePx = (uMouseInfo.xy - 0.5) * size;
    float aspectDist = length((px - mousePx) / max(vec2(size.y * 1.15), vec2(24.0)));
    float cursorLight = exp(-aspectDist * aspectDist * 2.15) * hoverAmt;
    float topSheen = clamp(1.0 - qt_TexCoord0.y * 1.75, 0.0, 1.0) * (uIsGlass > 0.5 ? 0.12 : 0.04);

    float borderBand = smoothstep(-1.6, -0.30, dist) * shapeAlpha;
    float cursorRim = exp(-aspectDist * aspectDist * 1.35) * hoverAmt;
    float borderStrength = mix(0.14, 0.78, isActive) + cursorRim * 0.82 + pressAmt * 0.24;
    vec3 borderCol = mix(vec3(0.86, 0.92, 1.0), gradCol, clamp(isActive * 0.72 + cursorRim * 0.65, 0.0, 1.0));

    float rp = clamp(uRippleInfo.z, 0.0, 1.0);
    float rippleGlow = 0.0;
    if (rp > 0.001 && rp < 0.999) {
        vec2 clickPx = (uRippleInfo.xy - 0.5) * size;
        float dClick = length(px - clickPx) / max(size.x * 0.75, 32.0);
        rippleGlow = exp(-pow((dClick - rp * 1.05) * 6.5, 2.0)) * (1.0 - rp) * 0.42;
    }

    vec3 col = baseCol * baseAlpha;
    col += mix(gradCol, vec3(1.0), 0.28) * cursorLight * (0.24 + 0.14 * pressAmt);
    col += vec3(1.0) * topSheen * (0.6 + 0.4 * hoverAmt);
    col += mix(pCol, vec3(1.0), 0.45) * rippleGlow;
    col += borderCol * borderBand * borderStrength;

    float finalAlpha = clamp(baseAlpha + cursorLight * 0.24 + borderBand * borderStrength * 0.62 + rippleGlow * 0.5 + topSheen * 0.35, 0.0, 0.96) * shapeAlpha;
    fragColor = vec4(clamp(col, 0.0, 1.0) * shapeAlpha, finalAlpha) * qt_Opacity;
}
