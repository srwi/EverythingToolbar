using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Helpers;

namespace EverythingToolbar.App.Services
{
    public class DefaultFilterProvider : ObservableObject
    {
        public Filter AllFilter { get; }

        public ObservableCollection<Filter> DefaultFilters { get; }

        public ObservableCollection<Filter> Filters => GetReorderedFilters();

        private readonly ISettings _settings;

        public DefaultFilterProvider(IFilterNames names, ISettings settings)
        {
            _settings = settings;

            AllFilter = new Filter { Name = names.All, Icon = Glyph("\xE71D") };

            DefaultFilters =
            [
                AllFilter,
                new()
                {
                    Name = names.File,
                    Icon = Glyph("\xE7C3"),
                    Search = "file:",
                },
                new()
                {
                    Name = names.Folder,
                    Icon = Glyph("\xE8B7"),
                    Search = "folder:",
                },
                new()
                {
                    Name = names.Audio,
                    Icon = Glyph("\xE8D6"),
                    Macro = "audio",
                    Search =
                        "ext:aac;ac3;adt;adts;aif;aifc;aiff;amr;ape;au;cda;dts;ec3;fla;flac;lpcm;m1a;m2a;m3u;m3u8;"
                        + "m4a;m4b;m4p;mid;midi;mka;mp2;mp3;mpa;mpc;oga;ogg;opus;ra;rmi;snd;wav;wax;weba;wma",
                },
                new()
                {
                    Name = names.Compressed,
                    Icon = Glyph("\xE7B8"),
                    Macro = "zip",
                    Search =
                        "ext:7z;ace;arj;bz2;cab;gz;gzip;jar;r00;r01;r02;r03;r04;r05;r06;r07;r08;r09;r10;r11;r12;"
                        + "r13;r14;r15;r16;r17;r18;r19;r20;r21;r22;r23;r24;r25;r26;r27;r28;r29;rar;tar;tgz;z;zip",
                },
                new()
                {
                    Name = names.Document,
                    Icon = Glyph("\xF585"),
                    Macro = "doc",
                    Search =
                        "ext:asm;c;cc;chm;cpp;cs;css;csv;cxx;doc;docm;docx;dot;dotm;dotx;efu;epub;h;hpp;htm;html;hxx;"
                        + "ini;java;js;json;lua;md;mht;mhtml;mobi;odp;ods;odt;ofd;pdf;php;pl;potm;potx;ppam;pps;ppsm;"
                        + "ppsx;ppt;pptm;pptx;ps1xml;pssc;pub;py;rtf;sldm;sldx;sql;tsv;txt;vb;vsd;wpd;wps;wri;"
                        + "xlam;xls;xlsb;xlsm;xlsx;xltm;xltx;xml;xsl",
                },
                new()
                {
                    Name = names.Executable,
                    Icon = Glyph("\xECAA"),
                    Macro = "exe",
                    Search = "ext:bat;cmd;exe;msi;msp;msu;ps1;scr;vbs",
                },
                new()
                {
                    Name = names.Picture,
                    Icon = Glyph("\xE8B9"),
                    Macro = "pic",
                    Search =
                        "ext:ani;apng;avif;avifs;bmp;bpg;cur;dds;gif;heic;heics;heif;heifs;hif;ico;jfi;jfif;jif;"
                        + "jpe;jpeg;jpg;jxl;jxr;pcx;png;psb;psd;svg;tga;tif;tiff;wdp;webp;wmf",
                },
                new()
                {
                    Name = names.Video,
                    Icon = Glyph("\xE714"),
                    Macro = "video",
                    Search =
                        "ext:3g2;3gp;3gp2;3gpp;amv;asf;asx;avi;bdmv;bik;d2v;divx;drc;dsa;dsm;dss;dsv;evo;f4v;flc;"
                        + "fli;flic;flv;hdmov;ifo;ivf;m1v;m2p;m2t;m2ts;m2v;m4v;mkv;mod;mov;mp2v;mp4;mp4v;mpe;mpeg;"
                        + "mpg;mpls;mpv2;mpv4;mts;ogm;ogv;ogx;pss;pva;qt;ram;ratdvd;rm;rmm;rmvb;roq;rpm;smil;smk;"
                        + "swf;tod;tp;tpr;ts;tts;uvu;vob;vp6;webm;wm;wmp;wmv;wmx;wvx",
                },
            ];

            _settings.PropertyChanged += OnSettingsChanged;
        }

        private static string Glyph(string glyph) =>
            Environment.OSVersion.Version >= WindowsVersion.Windows10 ? glyph : "";

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ISettings.FilterOrder))
            {
                OnPropertyChanged(nameof(Filters));
            }
        }

        private ObservableCollection<Filter> GetReorderedFilters()
        {
            var reorderedIndices = GetValidFilterOrder();
            var reordered = reorderedIndices.Select(i => DefaultFilters[i]).ToList();
            return new ObservableCollection<Filter>(reordered);
        }

        public int[] GetValidFilterOrder()
        {
            var order = _settings.FilterOrder;
            var validOrder = FilterOrderValidator.GetValidFilterOrder(order, DefaultFilters.Count);

            if (
                !string.IsNullOrWhiteSpace(order) && validOrder.SequenceEqual(Enumerable.Range(0, DefaultFilters.Count))
            )
                _settings.FilterOrder = string.Empty;

            return validOrder;
        }
    }
}
