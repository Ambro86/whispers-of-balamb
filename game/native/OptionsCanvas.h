#pragma once
// FFVIII PC menu design coordinates. Rasterize only on value/selection changes.
// The game's normal sprite pass handles display mode, scaling and blending.
#include <gl/GL.h>
#include <cstring>

namespace {
constexpr int PageWidth = 1440, PageHeight = 968, RowCount = 15;
struct Page {
    char lines[4096];
    int selected;
    bool armed;
    unsigned revision;
};

class Canvas {
    HDC dc = nullptr;
    HBITMAP bitmap = nullptr;
    HGDIOBJ old = nullptr;
    DWORD* pixels = nullptr;
    int width, height;
    bool opaque;
public:
    Canvas(int w, int h, bool solid = false) : width(w), height(h), opaque(solid) {
        BITMAPINFO info{};
        info.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = width;
        info.bmiHeader.biHeight = -height;
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        info.bmiHeader.biCompression = BI_RGB;
        dc = CreateCompatibleDC(nullptr);
        if (!dc) return;
        bitmap = CreateDIBSection(dc, &info, DIB_RGB_COLORS, reinterpret_cast<void**>(&pixels), nullptr, 0);
        if (!bitmap) return;
        old = SelectObject(dc, bitmap);
        SetBkMode(dc, TRANSPARENT);
        memset(pixels, 0, width * height * sizeof(DWORD));
    }
    ~Canvas() {
        if (old) SelectObject(dc, old);
        if (bitmap) DeleteObject(bitmap);
        if (dc) DeleteDC(dc);
    }
    Canvas(const Canvas&) = delete;
    Canvas& operator=(const Canvas&) = delete;
    bool ok() const { return old && pixels; }
    void text(const char* line, int x, int y, int end, int h, int size, bool right = false,
              COLORREF color = RGB(255,255,255), int weight = FW_MEDIUM) {
        auto font = CreateFontW(-size, 0, 0, 0, weight, FALSE, FALSE, FALSE, DEFAULT_CHARSET,
            OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, ANTIALIASED_QUALITY, DEFAULT_PITCH, L"Segoe UI");
        auto previous = SelectObject(dc, font);
        SetTextColor(dc, color);
        RECT rc{x,y,end,y+h};
        wchar_t unicode[1024]{};
        MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,line,-1,unicode,1024);
        DrawTextW(dc, unicode, -1, &rc, DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX | (right ? DT_RIGHT : DT_LEFT));
        SelectObject(dc, previous);
        if (font) DeleteObject(font);
    }
    void fill(int x, int y, int w, int h, COLORREF color) {
        RECT rc{x,y,x+w,y+h};
        SetDCBrushColor(dc, color);
        FillRect(dc, &rc, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
    }
    void draw(Page page) {
        fill(0,0,width,height,RGB(9,8,10));
        fill(0,48,width,2,RGB(180,180,180));
        fill(0,108,width,2,RGB(180,180,180));
        text("?",65,48,102,58,43,false,RGB(255,255,255),FW_SEMIBOLD);
        const char* help = page.armed ? "Confirm again to reset across saves. Back cancels." :
            page.selected == RowCount-1 ? "Confirm to return to Game Options." :
            page.selected == 10 || page.selected == 11 ? "Confirm to replay these descriptions on the next visit." :
            "Up / Down to move.   Left / Right to adjust.   Back to return.";
        text(help,110,48,1400,58,31);
        text("Accessibility",52,120,1370,60,40,false,RGB(255,255,255),FW_SEMIBOLD);
        char* line = page.lines;
        for (int i=0; i<RowCount; ++i) {
            char* value = strchr(line, '\t');
            if (!value) break;
            *value++ = 0;
            char* next = strchr(value, '\n');
            if (next) *next++ = 0;
            int y = 183 + i * 51;
            bool selected = i == page.selected;
            if (selected) {
                fill(48,y,1344,51,RGB(245,223,218));
                for (int n=0; n<47; ++n)
                    fill(50,y+2+n,1340,1,RGB(170-n,56-n/2,40-n/3));
            } else fill(48,y+50,1344,1,RGB(67,66,69));
            text(line,82,y,970,50,32);
            text(value,970,y,1310,50,32,true,selected ? RGB(255,255,255) : RGB(224,224,225));
            if (selected && (i < 10 || i == 12 || i == 13)) {
                text("<",995,y,1040,50,32);
                text(">",1340,y,1380,50,32);
            }
            if (!next) break;
            line = next;
        }
    }
    bool upload(GLuint name, bool resize) {
        if (!ok() || !name || !glIsTexture(name)) return false;
        GdiFlush();
        for (int n=0; n<width*height; ++n) {
            auto p = pixels[n];
            pixels[n] = opaque ? (p | 0xff000000) : (((p & 255)<<24) | 0x00ffffff);
        }
        GLint oldTexture, alignment, length, rows, columns;
        glGetIntegerv(GL_TEXTURE_BINDING_2D,&oldTexture);
        glGetIntegerv(GL_UNPACK_ALIGNMENT,&alignment);
        glGetIntegerv(GL_UNPACK_ROW_LENGTH,&length);
        glGetIntegerv(GL_UNPACK_SKIP_ROWS,&rows);
        glGetIntegerv(GL_UNPACK_SKIP_PIXELS,&columns);
        glPixelStorei(GL_UNPACK_ALIGNMENT,4);
        glPixelStorei(GL_UNPACK_ROW_LENGTH,0);
        glPixelStorei(GL_UNPACK_SKIP_ROWS,0);
        glPixelStorei(GL_UNPACK_SKIP_PIXELS,0);
        glBindTexture(GL_TEXTURE_2D,name);
        constexpr GLenum bgra = 0x80e1;
        if (resize) glTexImage2D(GL_TEXTURE_2D,0,GL_RGBA,width,height,0,bgra,GL_UNSIGNED_BYTE,pixels);
        else glTexSubImage2D(GL_TEXTURE_2D,0,0,0,width,height,bgra,GL_UNSIGNED_BYTE,pixels);
        GLint w=0,h=0;
        glGetTexLevelParameteriv(GL_TEXTURE_2D,0,GL_TEXTURE_WIDTH,&w);
        glGetTexLevelParameteriv(GL_TEXTURE_2D,0,GL_TEXTURE_HEIGHT,&h);
        glBindTexture(GL_TEXTURE_2D,oldTexture);
        glPixelStorei(GL_UNPACK_ALIGNMENT,alignment);
        glPixelStorei(GL_UNPACK_ROW_LENGTH,length);
        glPixelStorei(GL_UNPACK_SKIP_ROWS,rows);
        glPixelStorei(GL_UNPACK_SKIP_PIXELS,columns);
        return w==width && h==height;
    }
};
}
