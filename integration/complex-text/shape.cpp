#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <new>
#include <vector>

#include "hb.h"
#include "tesselator.h"

#ifdef _WIN32
#define API extern "C" __declspec(dllexport)
#else
#define API extern "C"
#endif

struct PositionedGlyph {
    uint32_t index, cluster;
    int32_t advance, x, y;
};

API hb_font_t* vn_font_open(const char* data, unsigned length) {
    auto* blob = hb_blob_create(data, length, HB_MEMORY_MODE_DUPLICATE, nullptr, nullptr);
    auto* face = hb_face_create(blob, 0);
    hb_blob_destroy(blob);
    auto* font = hb_font_create(face);
    const bool valid = hb_face_get_glyph_count(face) > 0;
    hb_face_destroy(face);
    if (!valid) {
        hb_font_destroy(font);
        return nullptr;
    }
    hb_font_set_scale(font, 1024, 1024);
    return font;
}

API void vn_font_close(hb_font_t* font) { hb_font_destroy(font); }

API int vn_font_has(hb_font_t* font, uint32_t character) {
    hb_codepoint_t index = 0;
    return hb_font_get_nominal_glyph(font, character, &index) && index != 0;
}

API int vn_shape(hb_font_t* font, const uint16_t* text, int length, int language,
                 PositionedGlyph* result, int capacity) {
    auto* buffer = hb_buffer_create();
    hb_buffer_add_utf16(buffer, text, length, 0, length);
    hb_buffer_set_direction(buffer, HB_DIRECTION_LTR);
    const char* tag = language == 1 ? "hi" : language == 2 ? "th" : "ro";
    hb_buffer_set_language(buffer, hb_language_from_string(tag, 2));
    hb_buffer_guess_segment_properties(buffer);
    hb_shape(font, buffer, nullptr, 0);
    unsigned count = 0;
    const auto* info = hb_buffer_get_glyph_infos(buffer, &count);
    const auto* pos = hb_buffer_get_glyph_positions(buffer, nullptr);
    if (result && count <= static_cast<unsigned>(capacity)) {
        for (unsigned i = 0; i < count; ++i)
            result[i] = {info[i].codepoint, info[i].cluster, pos[i].x_advance, pos[i].x_offset, pos[i].y_offset};
    }
    hb_buffer_destroy(buffer);
    return static_cast<int>(count);
}

struct Point { float x, y; };
struct Outline {
    TESStesselator* tess;
    std::vector<Point> contour;

    void close() {
        if (contour.size() > 2)
            tessAddContour(tess, 2, contour.data(), sizeof(Point), static_cast<int>(contour.size()));
        contour.clear();
    }
};

static void move_to(hb_draw_funcs_t*, void* data, hb_draw_state_t*, float x, float y, void*) {
    auto& outline = *static_cast<Outline*>(data);
    outline.close();
    outline.contour.push_back({x, y});
}

static void line_to(hb_draw_funcs_t*, void* data, hb_draw_state_t*, float x, float y, void*) {
    static_cast<Outline*>(data)->contour.push_back({x, y});
}

static void quadratic_to(hb_draw_funcs_t*, void* data, hb_draw_state_t* state,
                         float cx, float cy, float x, float y, void*) {
    auto& points = static_cast<Outline*>(data)->contour;
    const float bend = std::max(std::abs(state->current_x - 2*cx + x),
                                std::abs(state->current_y - 2*cy + y));
    // A quadratic's chord error is at most this second difference / (4 * n²).
    const int steps = std::max(1, static_cast<int>(std::ceil(std::sqrt(bend / 16.f))));
    for (int i = 1; i <= steps; ++i) {
        const float t = static_cast<float>(i) / steps, u = 1.f - t;
        points.push_back({u*u*state->current_x + 2*u*t*cx + t*t*x,
                          u*u*state->current_y + 2*u*t*cy + t*t*y});
    }
}

static void cubic_to(hb_draw_funcs_t*, void* data, hb_draw_state_t* state,
                     float ax, float ay, float bx, float by, float x, float y, void*) {
    auto& points = static_cast<Outline*>(data)->contour;
    const float bend = std::max({std::abs(state->current_x - 2*ax + bx),
        std::abs(state->current_y - 2*ay + by), std::abs(ax - 2*bx + x), std::abs(ay - 2*by + y)});
    const int steps = std::max(1, static_cast<int>(std::ceil(std::sqrt(bend * 0.75f / 4.f))));
    for (int i = 1; i <= steps; ++i) {
        const float t = static_cast<float>(i) / steps, u = 1.f - t;
        points.push_back({u*u*u*state->current_x + 3*u*u*t*ax + 3*u*t*t*bx + t*t*t*x,
                          u*u*u*state->current_y + 3*u*u*t*ay + 3*u*t*t*by + t*t*t*y});
    }
}

static void close_path(hb_draw_funcs_t*, void* data, hb_draw_state_t*, void*) {
    static_cast<Outline*>(data)->close();
}

struct Triangles { std::vector<float> xy; };

API Triangles* vn_outline(hb_font_t* font, uint32_t glyph) {
    auto* tess = tessNewTess(nullptr);
    if (!tess)
        return nullptr;
    Outline outline{tess, {}};
    auto* draw = hb_draw_funcs_create();
    hb_draw_funcs_set_move_to_func(draw, move_to, nullptr, nullptr);
    hb_draw_funcs_set_line_to_func(draw, line_to, nullptr, nullptr);
    hb_draw_funcs_set_quadratic_to_func(draw, quadratic_to, nullptr, nullptr);
    hb_draw_funcs_set_cubic_to_func(draw, cubic_to, nullptr, nullptr);
    hb_draw_funcs_set_close_path_func(draw, close_path, nullptr, nullptr);
    hb_font_draw_glyph(font, glyph, draw, &outline);
    outline.close();
    hb_draw_funcs_destroy(draw);

    auto* result = new Triangles;
    if (tessTesselate(tess, TESS_WINDING_NONZERO, TESS_POLYGONS, 3, 2, nullptr)) {
        const auto* elements = tessGetElements(tess);
        const auto* vertices = tessGetVertices(tess);
        for (int i = 0; i < tessGetElementCount(tess); ++i) {
            const auto* triangle = elements + 3*i;
            if (std::find(triangle, triangle + 3, TESS_UNDEF) != triangle + 3)
                continue;
            for (int j = 0; j < 3; ++j) {
                result->xy.push_back(vertices[2*triangle[j]]);
                result->xy.push_back(vertices[2*triangle[j] + 1]);
            }
        }
    }
    tessDeleteTess(tess);
    return result;
}

API const float* vn_outline_data(const Triangles* outline, int* count) {
    *count = static_cast<int>(outline->xy.size());
    return outline->xy.data();
}

API void vn_outline_close(Triangles* outline) { delete outline; }
