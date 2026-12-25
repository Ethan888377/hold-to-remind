// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace HoldToRemind
{
    public class ParseResult
    {
        public DateTime? When;      // when the thing happens
        public int LeadMinutes = Parser.DefaultLead;
        public string Title = "";
        public string Error;        // cannot be saved yet
        public bool NoTime;         // because there is no time in it
        public string Warning;      // can be saved, but only after the user confirms

        // Less than the lead time left: remind at the time itself
        public DateTime RemindAt(DateTime now)
        {
            DateTime early = When.Value.AddMinutes(-LeadMinutes);
            return early > now ? early : When.Value;
        }
    }

    // Turns a spoken Chinese sentence into a time and a title. No Windows dependency.
    public static class Parser
    {
        public const int DefaultLead = 10;

        const string Digits = "零〇一二两三四五六七八九十";
        const string N = "(?:\\d+|[" + Digits + "]+)";
        const string NotAfterNumber = "(?<![\\d.:第" + Digits + "])";
        const string Part = "(?:(?<=[今明])(?:早上|晚上|早|晚)|凌晨|清晨|早上|早晨|上午|中午|下午|午后|傍晚|晚上|夜里|夜晚|半夜|深夜)";
        const string After = "(?:之后|以后|过后|后(?!天|面|台|续|勤))";
        const string Measure = "[个人位名台份件条张箱套吨万千百天次页家元块年月号点楼层]";
        // Minutes without 分 must look like minutes: 三点十五, 三点零五, 3点05
        const string BareMinute = "(?:[0-5]\\d|[零〇][" + Digits + "]|[二三四五]?十[一二三四五六七八九]?)(?!\\d|" + Measure + ")";

        static readonly Regex Clock = new Regex(
            "(?<p>" + Part + ")?" + NotAfterNumber + "(?<h>" + N + ")" +
            "(?:(?<w>点钟|点|时)(?:(?<half>半)|(?<q>[一三13])刻|(?<m>" + N + ")分|(?<m>" + BareMinute + "))?(?<sharp>整)?" +
            "|:(?<m>[0-5]\\d)(?!\\d))(?:\\s*(?<ap>[AaPp][Mm]))?(?:之前|以前|的时候|左右|前(?![台面往]))?");
        static readonly Regex RangeEnd = new Regex(
            "^(?:到|至|-|~|—)(?:" + Part + ")?" + N + "(?:(?:点钟|点|时)(?:半|[一三]刻|" + N + "分|" + BareMinute + ")?|:[0-5]\\d)");
        static readonly Regex PartOnly = new Regex(Part);

        static readonly Regex Duration = new Regex(
            "(?<pre>再过|过)?" + NotAfterNumber +
            "(?:(?<h>\\d+(?:\\.\\d+)?|" + N + ")(?<hh>个半)(?:小时|钟头)" +
            "|(?<h>\\d+(?:\\.\\d+)?|" + N + ")个?(?:小时|钟头)(?<hh>半)?" +
            "|(?<hh>半)个?(?:小时|钟头))?" +
            "零?(?:(?<m>" + N + "|半)分钟?|(?<q>" + N + ")刻钟)?(?:(?<s>" + N + ")秒钟?)?(?<post>" + After + ")?");

        static readonly Regex Lead = new Regex(
            "提前(?:(?<hh>半)个?小时|(?<n>" + N + ")(?<u>分钟?|个?小时|天)|(?<q>" + N + ")刻钟)(?=提醒|通知|叫|[,。.!]?$)");
        static readonly Regex NoLead = new Regex("(?:不用|不要|不必)提前(?=提醒|通知|叫|[,。.!]?$)|(?:准时|到点|到时)(?=提醒|通知|叫我)");

        static readonly Regex Relative = new Regex("大后天|后天|明天|明日|今天|今日|(?:今|明)(?=早|晚)");
        static readonly Regex Weekday = new Regex("(?<pre>下下|下|这|本|每)?个?(?:周|星期|礼拜)(?<w>[一二三四五六日天1-6])(?![点:时\\d])");
        static readonly Regex MonthDay = new Regex("(?:(?<y>\\d{4})年)?" + NotAfterNumber + "(?<mo>" + N + ")月(?<d>" + N + ")[号日]?(?!点|:|\\d)");
        static readonly Regex NextMonth = new Regex("下个?月(?<d>" + N + ")[号日]");
        static readonly Regex DayOnly = new Regex("(?<!月)" + NotAfterNumber + "(?<d>" + N + ")(?:号(?![楼仓门线库桌厅机车泵井阀院店])|日(?![本子元常]))");
        static readonly Regex DaysLater = new Regex(NotAfterNumber + "(?<n>" + N + ")(?:(?<day>天)|个?(?:星期|周|礼拜))" + After);

        static readonly Regex Repeat = new Regex("每天|每日|每周|每个|每星期|每礼拜|每月|每年|每隔|天天");
        static readonly Regex VagueDay = new Regex("周末|月底|月初|月中|年底|下周(?![一二三四五六日天1-6])|下个?星期(?![一二三四五六日天])");

        class Day
        {
            public int Start, End;
            public DateTime Date;
            public int RollDays, RollMonths, RollYears;  // next occurrence when the time has passed
            public bool Today;
        }

        public static ParseResult Parse(string input, DateTime now)
        {
            ParseResult r = new ParseResult();
            string text = Normalize(input);
            if (text.Length == 0) { r.Error = ""; return r; }
            List<int[]> cut = new List<int[]>();

            Match lead = Lead.Match(text);
            if (lead.Success)
            {
                if (lead.Groups["hh"].Success) r.LeadMinutes = 30;
                else if (lead.Groups["q"].Success) r.LeadMinutes = ToInt(lead.Groups["q"].Value) * 15;
                else
                {
                    string unit = lead.Groups["u"].Value;
                    int scale = unit.EndsWith("天") ? 1440 : unit.EndsWith("小时") ? 60 : 1;
                    r.LeadMinutes = Math.Min(ToInt(lead.Groups["n"].Value), 10000) * scale;
                }
            }
            else
            {
                lead = NoLead.Match(text);
                if (lead.Success) r.LeadMinutes = 0;
            }
            // Same length, so that positions stay valid
            if (lead.Success) text = Blank(text, lead);

            Match duration = FindDuration(text);
            if (duration != null)
            {
                double minutes = 0;
                Group g = duration.Groups["h"];
                if (g.Success) minutes += ToDouble(g.Value) * 60;
                if (duration.Groups["hh"].Success) minutes += 30;
                g = duration.Groups["m"];
                if (g.Success) minutes += g.Value == "半" ? 0.5 : ToInt(g.Value);
                g = duration.Groups["q"];
                if (g.Success) minutes += ToInt(g.Value) * 15;
                g = duration.Groups["s"];
                if (g.Success) minutes += ToInt(g.Value) / 60.0;
                if (minutes > 0 && minutes < 5000000)
                {
                    r.When = now.AddMinutes(minutes);
                    CutAll(Duration, text, duration.Value, cut);
                }
            }

            if (r.When == null)
            {
                try { FindClockTime(text, now, r, cut); }
                catch (ArgumentOutOfRangeException) { r.Error = "没有这个日期，请再说一遍"; }
            }
            if (Repeat.IsMatch(text)) r.Warning = "暂不支持重复提醒，只会提醒这一次";

            r.Title = MakeTitle(text, cut);
            if (r.When == null && r.Error == null) { r.Error = "没听出几点，请再说一下时间"; r.NoTime = true; }
            if (r.Error == null && r.When <= now) r.Error = "这个时间已经过了：" + Describe(r.When.Value, now);
            return r;
        }

        // People repeat themselves: "一分钟后，一分钟后提醒我报价"
        static void CutAll(Regex regex, string text, string value, List<int[]> cut)
        {
            foreach (Match m in regex.Matches(text))
                if (m.Value == value) cut.Add(new int[] { m.Index, m.Index + m.Length });
        }

        static Match FindDuration(string text)
        {
            foreach (Match m in Duration.Matches(text))
            {
                bool any = m.Groups["h"].Success || m.Groups["hh"].Success || m.Groups["m"].Success || m.Groups["q"].Success || m.Groups["s"].Success;
                if (any && (m.Groups["pre"].Success || m.Groups["post"].Success)) return m;
            }
            return null;
        }

        static void FindClockTime(string text, DateTime now, ParseResult r, List<int[]> cut)
        {
            List<Day> days = FindDays(text, now);

            Match clock = null;
            int best = 0;
            foreach (Match m in Clock.Matches(text))
            {
                int hour = ToInt(m.Groups["h"].Value);
                if (hour > 24 || (m.Groups["m"].Success && ToInt(m.Groups["m"].Value) > 59)) continue;
                bool afterDay = days.Exists(delegate(Day x) { return x.End == m.Index; });
                bool precise = m.Groups["m"].Success || m.Groups["half"].Success || m.Groups["q"].Success
                    || m.Groups["sharp"].Success || m.Groups["w"].Value == "点钟" || m.Groups["ap"].Success;
                int score = m.Groups["p"].Success ? 4 : precise ? 3 : afterDay ? 2 : 1;
                // 买一点水果, 有一点忙: "a little", not one o'clock
                if (score == 1 && m.Groups["h"].Value == "一" && m.Index > 0 && ",。.;! 在到于从".IndexOf(text[m.Index - 1]) < 0) continue;
                if (score > best) { best = score; clock = m; }
            }

            Day day = null;
            foreach (Day d in days)
            {
                if (day == null) day = d;
                else if (clock != null && d.End <= clock.Index) day = d;   // the one closest before the time
            }
            if (day != null) cut.Add(new int[] { day.Start, day.End });
            foreach (Day d in days)
                if (d.Date != day.Date) r.Warning = "听到了不止一个日期，请核对";
            if (day == null && VagueDay.IsMatch(text)) r.Warning = "没听出具体是哪天，请核对";
            if (clock == null) return;

            int end = clock.Index + clock.Length;
            Match range = RangeEnd.Match(text.Substring(end));
            if (range.Success) end += range.Length;
            cut.Add(new int[] { clock.Index, end });
            CutAll(Clock, text, clock.Value, cut);

            string part = clock.Groups["p"].Value;
            if (part == "")
            {
                Match p = PartOnly.Match(text);
                if (p.Success) { part = p.Value; cut.Add(new int[] { p.Index, p.Index + p.Length }); }
            }
            if (clock.Groups["ap"].Success) part = clock.Groups["ap"].Value.ToLower() == "am" ? "凌晨" : "下午";

            string spoken = clock.Groups["h"].Value;
            int h = ToInt(spoken);
            int minute = clock.Groups["half"].Success ? 30 : clock.Groups["q"].Success ? 15 * ToInt(clock.Groups["q"].Value)
                : clock.Groups["m"].Success ? ToInt(clock.Groups["m"].Value) : 0;
            bool exact = h == 0 || h > 12 || spoken.StartsWith("0");
            DateTime date = day == null ? now.Date : day.Date;
            DateTime when;

            if (part != "" && !exact)
            {
                bool night = part.IndexOf('晚') >= 0 && part != "傍晚" || part.IndexOf('夜') >= 0;
                int hour = h;
                if (part == "中午") { if (h <= 3) hour = h + 12; }
                else if (part == "下午" || part == "午后" || part == "傍晚") { if (h < 12) hour = h + 12; }
                else if (night)
                {
                    if (h >= 5 && h < 12) hour = h + 12;
                    else
                    {
                        hour = h % 12;
                        if (day != null || now.Hour >= 5) hour += 24;   // 今晚一点 is after midnight
                    }
                }
                else if (part == "凌晨") hour = h % 12;
                when = date.AddHours(hour).AddMinutes(minute);
                if (day == null && when <= now) when = when.AddDays(1);
            }
            else if (exact || (day != null && !day.Today))
            {
                int hour = !exact && h <= 6 ? h + 12 : h;
                when = date.AddHours(hour).AddMinutes(minute);
                if (day == null && when <= now) when = when.AddDays(1);
            }
            else
            {
                // Only "三点": the next one from now, not in the small hours
                DateTime early = date.AddHours(h).AddMinutes(minute), late = early.AddHours(12);
                if (h >= 7 && early > now) when = early;
                else if (h < 12 && late > now || h == 12 && now.Hour >= 18) when = late;
                else if (day != null) when = h == 12 ? early : late;
                else when = (h >= 7 ? early : late).AddDays(1);
            }

            if (day != null && when <= now)
                when = when.AddDays(day.RollDays).AddMonths(day.RollMonths).AddYears(day.RollYears);
            r.When = when;
        }

        static List<Day> FindDays(string text, DateTime now)
        {
            List<Day> list = new List<Day>();
            DateTime today = now.Date;
            foreach (Match m in Relative.Matches(text))
            {
                int n = m.Value == "大后天" ? 3 : m.Value == "后天" ? 2 : m.Value[0] == '明' ? 1 : 0;
                Add(list, m, today.AddDays(n)).Today = n == 0;
            }
            foreach (Match m in Weekday.Matches(text))
            {
                string w = m.Groups["w"].Value, pre = m.Groups["pre"].Value;
                int target = w == "日" || w == "天" ? 7 : ToInt(w);
                int current = today.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)today.DayOfWeek;
                DateTime date = today.AddDays(target - current);
                if (pre == "下") date = date.AddDays(7);
                else if (pre == "下下") date = date.AddDays(14);
                else if ((pre == "" || pre == "每") && date < today) date = date.AddDays(7);
                Day d = Add(list, m, date);
                if (pre == "" || pre == "每") d.RollDays = 7;
            }
            foreach (Match m in MonthDay.Matches(text))
            {
                bool year = m.Groups["y"].Success;
                DateTime date = new DateTime(year ? ToInt(m.Groups["y"].Value) : today.Year, ToInt(m.Groups["mo"].Value), ToInt(m.Groups["d"].Value));
                if (!year && date < today) date = date.AddYears(1);
                Day d = Add(list, m, date);
                if (!year) d.RollYears = 1;
            }
            foreach (Match m in NextMonth.Matches(text))
            {
                DateTime first = today.AddDays(1 - today.Day).AddMonths(1);
                Add(list, m, new DateTime(first.Year, first.Month, ToInt(m.Groups["d"].Value)));
            }
            foreach (Match m in DayOnly.Matches(text))
            {
                int n = ToInt(m.Groups["d"].Value);
                if (n < 1 || n > 31) throw new ArgumentOutOfRangeException();
                DateTime first = today.AddDays(1 - today.Day);
                while (n > DateTime.DaysInMonth(first.Year, first.Month) || first.AddDays(n - 1) < today) first = first.AddMonths(1);
                Add(list, m, first.AddDays(n - 1)).RollMonths = 1;
            }
            foreach (Match m in DaysLater.Matches(text))
            {
                int n = Math.Min(ToInt(m.Groups["n"].Value), 10000);
                Add(list, m, today.AddDays(m.Groups["day"].Success ? n : n * 7));
            }
            list.Sort(delegate(Day a, Day b) { return a.Start.CompareTo(b.Start); });
            return list;
        }

        static Day Add(List<Day> list, Match m, DateTime date)
        {
            Day d = new Day();
            d.Start = m.Index;
            d.End = m.Index + m.Length;
            d.Date = date;
            // 下个月3号 also matches as 3号: keep the longer match
            Day longer = list.Find(delegate(Day x) { return x.Start <= d.Start && x.End >= d.End; });
            if (longer == null) list.Add(d);
            return d;
        }

        static string MakeTitle(string text, List<int[]> cut)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                bool gone = false;
                foreach (int[] c in cut)
                {
                    int start = c[0] > 0 && "在到于从".IndexOf(text[c[0] - 1]) >= 0 ? c[0] - 1 : c[0];
                    if (i >= start && i < c[1]) gone = true;
                }
                if (!gone && text[i] != Hole) sb.Append(text[i]);
            }
            string t = Regex.Replace(sb.ToString(), "[,]{2,}", ",");
            const string Trim = " ,。.;:!?、";
            string before;
            do
            {
                before = t;
                t = t.Trim(Trim.ToCharArray());
                t = Regex.Replace(t, "^(?:嗯+|呃+|那个|请(?=你|帮|提醒|在)|麻烦|你(?=帮|提醒)|帮我|给我(?=设|定|建|加)|(?:设置?|定|建|新建|加|添加)一?个?(?:提醒|闹钟)|(?:记得)?(?:提醒一下我|提醒我一下|提醒我|提醒一下|叫我|通知我)要?|记得|别忘了|我要|我得|我(?=需要)|的)", "");
                t = Regex.Replace(t, "(?:请|记得|再)?(?:提醒我一下|提醒一下我|提醒我|提醒一下|通知我|叫我一下|叫我|叫一下我)$|的?提醒$", "");
            } while (t != before);
            return t.Replace(",", "，");
        }

        const char Hole = '\u0001';

        static string Blank(string text, Match m)
        {
            return text.Substring(0, m.Index) + new string(Hole, m.Length) + text.Substring(m.Index + m.Length);
        }

        static string Normalize(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in s ?? "")
            {
                if (c >= '\uFF01' && c <= '\uFF5E') sb.Append((char)(c - 0xFEE0));
                else if (c == '\u3000' || c == '\r' || c == '\n' || c == '\t') sb.Append(' ');
                else if (c == '點') sb.Append('点');
                else sb.Append(c);
            }
            string t = Regex.Replace(sb.ToString(), "(?<=[^\\x00-\\x7f]) +| +(?=[^\\x00-\\x7f])", "");
            // Two ways in which the speech model often writes a time
            t = Regex.Replace(t, "点,(?=[一二三1-3]刻|\\d{1,2}分(?!钟))", "点").Replace("按小时后", "半小时后");
            return Regex.Replace(t, " *: *(?=\\d)", ":").Trim();
        }

        static double ToDouble(string s)
        {
            return s.IndexOf('.') >= 0 ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : ToInt(s);
        }

        public static int ToInt(string s)
        {
            int n;
            if (int.TryParse(s, out n)) return n;
            int ten = s.IndexOf('十');
            if (ten < 0)
            {
                foreach (char c in s) n = Math.Min(n * 10 + Value(c), 1000000);
                return s[0] >= '0' && s[0] <= '9' ? int.MaxValue : n;   // digits that do not fit an int
            }
            int high = ten == 0 ? 1 : ToInt(s.Substring(0, ten));
            return high * 10 + (ten == s.Length - 1 ? 0 : ToInt(s.Substring(ten + 1)));
        }

        static int Value(char c)
        {
            if (c == '〇') return 0;
            if (c == '两') return 2;
            return Math.Max(0, "零一二三四五六七八九".IndexOf(c));
        }

        public static string Describe(DateTime t, DateTime now)
        {
            int days = (t.Date - now.Date).Days;
            string week = "周" + "日一二三四五六"[(int)t.DayOfWeek];
            string date = days == 0 ? "今天" : days == 1 ? "明天" : days == 2 ? "后天" : days == -1 ? "昨天"
                : (t.Year == now.Year ? "" : t.Year + "年") + t.Month + "月" + t.Day + "日";
            return date + "（" + week + "）" + t.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
