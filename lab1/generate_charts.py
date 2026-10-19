import math

def create_svg_line_chart(title, x_label, y_label, x_data, y_data, filename, width=650, height=380, color="#3b82f6", y_format="{:.2f}", baseline_ideal=False):
    padding_left = 75
    padding_right = 40
    padding_top = 60
    padding_bottom = 55
    plot_w = width - padding_left - padding_right
    plot_h = height - padding_top - padding_bottom

    min_y = 0
    max_y = max(y_data) * 1.15
    if baseline_ideal:
        max_y = max(max_y, max(x_data) * 1.05)

    def x_pos(i):
        return padding_left + (i / (len(x_data) - 1)) * plot_w

    def y_pos(val):
        return padding_top + plot_h - ((val - min_y) / (max_y - min_y)) * plot_h

    # Gridlines & Y-ticks
    grid_lines = []
    y_ticks = 5
    for i in range(y_ticks + 1):
        val = min_y + (max_y - min_y) * (i / y_ticks)
        yp = y_pos(val)
        grid_lines.append(f'<line x1="{padding_left}" y1="{yp:.1f}" x2="{width - padding_right}" y2="{yp:.1f}" stroke="#e2e8f0" stroke-width="1" />')
        grid_lines.append(f'<text x="{padding_left - 12}" y="{yp + 4:.1f}" text-anchor="end" font-family="system-ui, -apple-system, sans-serif" font-size="11" fill="#64748b">{y_format.format(val)}</text>')

    # X-ticks
    x_ticks_svg = []
    for i, x_val in enumerate(x_data):
        xp = x_pos(i)
        x_ticks_svg.append(f'<line x1="{xp:.1f}" y1="{padding_top + plot_h}" x2="{xp:.1f}" y2="{padding_top + plot_h + 5}" stroke="#94a3b8" stroke-width="1.5" />')
        x_ticks_svg.append(f'<text x="{xp:.1f}" y="{padding_top + plot_h + 20}" text-anchor="middle" font-family="system-ui, -apple-system, sans-serif" font-size="11" fill="#475569">{x_val}</text>')

    # Ideal linear speedup if requested
    ideal_svg = ""
    if baseline_ideal:
        ideal_pts = []
        for i, xv in enumerate(x_data):
            ideal_pts.append(f"{x_pos(i):.1f},{y_pos(xv):.1f}")
        ideal_svg = f'<polyline fill="none" stroke="#cbd5e1" stroke-width="2" stroke-dasharray="4 4" points="{" ".join(ideal_pts)}" />'
        ideal_svg += f'<text x="{width - padding_right - 10}" y="{y_pos(x_data[-1]) - 8}" text-anchor="end" font-family="system-ui, sans-serif" font-size="10" fill="#94a3b8">Linear ideal</text>'

    # Data points and line
    pts = [f"{x_pos(i):.1f},{y_pos(y):.1f}" for i, y in enumerate(y_data)]
    polyline = f'<polyline fill="none" stroke="{color}" stroke-width="3" points="{" ".join(pts)}" />'

    circles = []
    for i, (xv, yv) in enumerate(zip(x_data, y_data)):
        xp = x_pos(i)
        yp = y_pos(yv)
        circles.append(f'<circle cx="{xp:.1f}" cy="{yp:.1f}" r="5" fill="#ffffff" stroke="{color}" stroke-width="2.5" />')
        circles.append(f'<text x="{xp:.1f}" y="{yp - 10:.1f}" text-anchor="middle" font-family="system-ui, -apple-system, sans-serif" font-size="11" font-weight="600" fill="{color}">{y_format.format(yv)}</text>')

    svg = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width} {height}" width="100%" height="auto" style="background: #ffffff; border-radius: 8px; border: 1px solid #e2e8f0; font-family: system-ui, -apple-system, sans-serif;">
    <rect width="{width}" height="{height}" fill="#ffffff" rx="8" />
    <text x="{width / 2}" y="32" text-anchor="middle" font-size="15" font-weight="700" fill="#1e293b">{title}</text>
    {' '.join(grid_lines)}
    <line x1="{padding_left}" y1="{padding_top + plot_h}" x2="{width - padding_right}" y2="{padding_top + plot_h}" stroke="#94a3b8" stroke-width="1.5" />
    <line x1="{padding_left}" y1="{padding_top}" x2="{padding_left}" y2="{padding_top + plot_h}" stroke="#94a3b8" stroke-width="1.5" />
    {ideal_svg}
    {polyline}
    {' '.join(circles)}
    {' '.join(x_ticks_svg)}
    <text x="{width / 2}" y="{height - 12}" text-anchor="middle" font-size="12" font-weight="600" fill="#475569">{x_label}</text>
    <text transform="rotate(-90)" x="{- (padding_top + plot_h / 2)}" y="24" text-anchor="middle" font-size="12" font-weight="600" fill="#475569">{y_label}</text>
</svg>"""
    with open(filename, "w", encoding="utf-8") as f:
        f.write(svg)

# Task 1a
threads_1a = [1, 2, 4, 8, 16, 32, 64]
time_1a = [0.810, 0.432, 0.242, 0.164, 0.169, 0.157, 0.171]
speedup_1a = [time_1a[0] / t for t in time_1a]
mem_1a = [35.6, 37.3, 39.9, 44.3, 52.3, 68.8, 100.8]

create_svg_line_chart("Task 1a: Execution Time vs Number of Threads", "Threads", "Time (seconds)", threads_1a, time_1a, "/home/sunflower/ReteleLabs/charts/task1a_time.svg", color="#2563eb", y_format="{:.3f}s")
create_svg_line_chart("Task 1a: Speed-up Relative to 1 Thread", "Threads", "Speed-up Factor (x)", threads_1a, speedup_1a, "/home/sunflower/ReteleLabs/charts/task1a_speedup.svg", color="#059669", y_format="{:.2f}x", baseline_ideal=False)
create_svg_line_chart("Task 1a: Peak Memory vs Number of Threads", "Threads", "Peak Memory (MB)", threads_1a, mem_1a, "/home/sunflower/ReteleLabs/charts/task1a_memory.svg", color="#d97706", y_format="{:.1f} MB")

# Task 1b Bar Chart
def create_task1b_bar_chart(filename):
    width, height = 650, 360
    methods = ["1. No Sync\n(Data Race)", "2. Mutex Lock\n(Synchronized)", "3. Per-Thread\n(Independent)"]
    times = [0.120, 2.408, 0.032]
    correct = ["Incorrect (16.5M / 50M)", "Correct (50,000,000)", "Correct (50,000,000)"]
    colors = ["#ef4444", "#f59e0b", "#10b981"]

    padding_left = 90
    padding_right = 50
    padding_top = 60
    padding_bottom = 70
    plot_w = width - padding_left - padding_right
    plot_h = height - padding_top - padding_bottom

    max_t = 2.6
    bar_width = 70

    grid = []
    for i in range(6):
        val = i * 0.5
        yp = padding_top + plot_h - (val / max_t) * plot_h
        grid.append(f'<line x1="{padding_left}" y1="{yp:.1f}" x2="{width - padding_right}" y2="{yp:.1f}" stroke="#e2e8f0" stroke-width="1" />')
        grid.append(f'<text x="{padding_left - 12}" y="{yp + 4:.1f}" text-anchor="end" font-size="11" fill="#64748b">{val:.1f} s</text>')

    bars = []
    for i, (m, t, c, col) in enumerate(zip(methods, times, correct, colors)):
        cx = padding_left + (i + 0.5) * (plot_w / len(methods))
        bx = cx - bar_width / 2
        bh = (t / max_t) * plot_h
        by = padding_top + plot_h - bh
        bars.append(f'<rect x="{bx:.1f}" y="{by:.1f}" width="{bar_width}" height="{bh:.1f}" fill="{col}" rx="4" />')
        bars.append(f'<text x="{cx:.1f}" y="{by - 10:.1f}" text-anchor="middle" font-size="12" font-weight="700" fill="{col}">{t:.3f} s</text>')
        # labels
        lines = m.split('\n')
        bars.append(f'<text x="{cx:.1f}" y="{padding_top + plot_h + 20:.1f}" text-anchor="middle" font-size="12" font-weight="600" fill="#1e293b">{lines[0]}</text>')
        bars.append(f'<text x="{cx:.1f}" y="{padding_top + plot_h + 36:.1f}" text-anchor="middle" font-size="11" fill="#64748b">{lines[1]}</text>')
        bars.append(f'<text x="{cx:.1f}" y="{padding_top + plot_h + 52:.1f}" text-anchor="middle" font-size="10" font-weight="600" fill="{col}">{c}</text>')

    svg = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width} {height}" width="100%" height="auto" style="background: #ffffff; border-radius: 8px; border: 1px solid #e2e8f0; font-family: system-ui, -apple-system, sans-serif;">
    <rect width="{width}" height="{height}" fill="#ffffff" rx="8" />
    <text x="{width / 2}" y="32" text-anchor="middle" font-size="15" font-weight="700" fill="#1e293b">Task 1b: Execution Time by Counting Strategy (12 Threads)</text>
    {' '.join(grid)}
    <line x1="{padding_left}" y1="{padding_top + plot_h}" x2="{width - padding_right}" y2="{padding_top + plot_h}" stroke="#94a3b8" stroke-width="1.5" />
    {' '.join(bars)}
    <text transform="rotate(-90)" x="{- (padding_top + plot_h / 2)}" y="28" text-anchor="middle" font-size="12" font-weight="600" fill="#475569">Execution Time (seconds)</text>
</svg>"""
    with open(filename, "w", encoding="utf-8") as f:
        f.write(svg)

create_task1b_bar_chart("/home/sunflower/ReteleLabs/charts/task1b_comparison.svg")

# Task 1c
workers_1c = [1, 2, 4, 8, 16, 32, 64]
time_1c = [1.388, 1.480, 1.963, 2.379, 3.485, 3.577, 4.540]
speedup_1c = [time_1c[0] / t for t in time_1c]
mem_1c = [68.5, 48.5, 56.5, 62.0, 72.8, 88.9, 119.8]

create_svg_line_chart("Task 1c: Execution Time vs Number of Consumer Workers", "Worker Threads", "Time (seconds)", workers_1c, time_1c, "/home/sunflower/ReteleLabs/charts/task1c_time.svg", color="#dc2626", y_format="{:.3f}s")
create_svg_line_chart("Task 1c: Speed-up Relative to 1 Worker (Bottleneck Overhead)", "Worker Threads", "Speed-up Factor (x)", workers_1c, speedup_1c, "/home/sunflower/ReteleLabs/charts/task1c_speedup.svg", color="#9333ea", y_format="{:.2f}x")
create_svg_line_chart("Task 1c: Peak Memory vs Number of Consumer Workers", "Worker Threads", "Peak Memory (MB)", workers_1c, mem_1c, "/home/sunflower/ReteleLabs/charts/task1c_memory.svg", color="#d97706", y_format="{:.1f} MB")

# Task 2 Charts
def create_task2_charts():
    # USB Flash Drive Breakdown
    threads = [1, 2, 4]
    usb_read = [20.248, 19.171, 19.154]
    usb_parse = [0.531, 0.277, 0.141]
    usb_total = [20.780, 19.475, 19.353]
    usb_speedup = [usb_total[0] / t for t in usb_total]
    usb_mem = [213.7, 346.0, 390.0]

    ssd_read = [0.295, 0.076, 0.073]
    ssd_parse = [0.526, 0.279, 0.146]
    ssd_total = [0.822, 0.362, 0.241]
    ssd_speedup = [ssd_total[0] / t for t in ssd_total]
    ssd_mem = [213.8, 347.9, 390.2]

    create_svg_line_chart("Task 2 (USB Drive): Execution Time vs Threads", "Threads", "Total Time (seconds)", threads, usb_total, "/home/sunflower/ReteleLabs/charts/task2_usb_time.svg", color="#ea580c", y_format="{:.2f}s")
    create_svg_line_chart("Task 2 (USB Drive): Speed-up vs Threads (I/O Bound)", "Threads", "Speed-up Factor (x)", threads, usb_speedup, "/home/sunflower/ReteleLabs/charts/task2_usb_speedup.svg", color="#0891b2", y_format="{:.2f}x")
    create_svg_line_chart("Task 2: Peak Memory vs Threads (USB &amp; NVMe)", "Threads", "Peak Memory (MB)", threads, usb_mem, "/home/sunflower/ReteleLabs/charts/task2_memory.svg", color="#b45309", y_format="{:.1f} MB")

    # Stacked bar chart: Read vs Parse time on USB vs SSD
    width, height = 700, 400
    padding_left = 80
    padding_right = 160
    padding_top = 60
    padding_bottom = 60
    plot_w = width - padding_left - padding_right
    plot_h = height - padding_top - padding_bottom

    max_t = 22.0
    labels = ["1 Thread", "2 Threads", "4 Threads"]
    bar_w = 40

    grid = []
    for i in range(5):
        val = i * 5.0
        yp = padding_top + plot_h - (val / max_t) * plot_h
        grid.append(f'<line x1="{padding_left}" y1="{yp:.1f}" x2="{width - padding_right}" y2="{yp:.1f}" stroke="#e2e8f0" stroke-width="1" />')
        grid.append(f'<text x="{padding_left - 12}" y="{yp + 4:.1f}" text-anchor="end" font-size="11" fill="#64748b">{val:.0f} s</text>')

    bars = []
    for i in range(3):
        cx = padding_left + (i + 0.5) * (plot_w / 3)
        # USB Drive Bar
        bx = cx - bar_w - 5
        r_h = (usb_read[i] / max_t) * plot_h
        p_h = (usb_parse[i] / max_t) * plot_h
        r_y = padding_top + plot_h - r_h
        p_y = r_y - p_h
        bars.append(f'<rect x="{bx:.1f}" y="{r_y:.1f}" width="{bar_w}" height="{r_h:.1f}" fill="#f97316" />')
        bars.append(f'<rect x="{bx:.1f}" y="{p_y:.1f}" width="{bar_w}" height="{p_h:.1f}" fill="#3b82f6" rx="3" />')
        bars.append(f'<text x="{bx + bar_w/2:.1f}" y="{p_y - 8:.1f}" text-anchor="middle" font-size="11" font-weight="700" fill="#ea580c">{usb_total[i]:.2f}s</text>')
        bars.append(f'<text x="{bx + bar_w/2:.1f}" y="{padding_top + plot_h + 18:.1f}" text-anchor="middle" font-size="10" font-weight="600" fill="#475569">USB</text>')

        # SSD Bar
        bx2 = cx + 5
        s_r_h = max(2, (ssd_read[i] / max_t) * plot_h)
        s_p_h = max(2, (ssd_parse[i] / max_t) * plot_h)
        s_r_y = padding_top + plot_h - s_r_h
        s_p_y = s_r_y - s_p_h
        bars.append(f'<rect x="{bx2:.1f}" y="{s_r_y:.1f}" width="{bar_w}" height="{s_r_h:.1f}" fill="#fdba74" />')
        bars.append(f'<rect x="{bx2:.1f}" y="{s_p_y:.1f}" width="{bar_w}" height="{s_p_h:.1f}" fill="#93c5fd" rx="3" />')
        bars.append(f'<text x="{bx2 + bar_w/2:.1f}" y="{s_p_y - 8:.1f}" text-anchor="middle" font-size="11" font-weight="700" fill="#2563eb">{ssd_total[i]:.2f}s</text>')
        bars.append(f'<text x="{bx2 + bar_w/2:.1f}" y="{padding_top + plot_h + 18:.1f}" text-anchor="middle" font-size="10" font-weight="600" fill="#475569">SSD</text>')

        bars.append(f'<text x="{cx:.1f}" y="{padding_top + plot_h + 38:.1f}" text-anchor="middle" font-size="12" font-weight="700" fill="#1e293b">{labels[i]}</text>')

    # Legend
    legend = """
    <g transform="translate(560, 80)">
        <rect x="0" y="0" width="130" height="135" fill="#f8fafc" stroke="#e2e8f0" rx="6" />
        <text x="10" y="20" font-size="11" font-weight="700" fill="#1e293b">Legend</text>
        <rect x="10" y="32" width="12" height="12" fill="#f97316" />
        <text x="28" y="42" font-size="10" fill="#334155">USB Read</text>
        <rect x="10" y="52" width="12" height="12" fill="#3b82f6" />
        <text x="28" y="62" font-size="10" fill="#334155">USB Parse</text>
        <rect x="10" y="76" width="12" height="12" fill="#fdba74" />
        <text x="28" y="86" font-size="10" fill="#334155">SSD Read</text>
        <rect x="10" y="96" width="12" height="12" fill="#93c5fd" />
        <text x="28" y="106" font-size="10" fill="#334155">SSD Parse</text>
    </g>
    """

    svg = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width} {height}" width="100%" height="auto" style="background: #ffffff; border-radius: 8px; border: 1px solid #e2e8f0; font-family: system-ui, -apple-system, sans-serif;">
    <rect width="{width}" height="{height}" fill="#ffffff" rx="8" />
    <text x="{width / 2}" y="32" text-anchor="middle" font-size="15" font-weight="700" fill="#1e293b">Task 2: Read vs Parse Time Breakdown (USB Flash vs NVMe SSD)</text>
    {' '.join(grid)}
    <line x1="{padding_left}" y1="{padding_top + plot_h}" x2="{width - padding_right}" y2="{padding_top + plot_h}" stroke="#94a3b8" stroke-width="1.5" />
    {' '.join(bars)}
    {legend}
    <text transform="rotate(-90)" x="{- (padding_top + plot_h / 2)}" y="28" text-anchor="middle" font-size="12" font-weight="600" fill="#475569">Time (seconds)</text>
</svg>"""
    with open("/home/sunflower/ReteleLabs/charts/task2_breakdown.svg", "w", encoding="utf-8") as f:
        f.write(svg)

create_task2_charts()
print("All charts generated successfully in /home/sunflower/ReteleLabs/charts/")
