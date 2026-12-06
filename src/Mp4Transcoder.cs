using FFmpeg.AutoGen;

namespace MyTube;

/// <summary>
/// FFmpeg.AutoGen(네이티브 libav*)을 직접 호출해 WebM(VP8/VP9 + Opus)을
/// MP4(H.264 + AAC)로 in-process 변환한다. 외부 ffmpeg.exe를 사용하지 않는다.
///
/// 네이티브 공유 라이브러리(avcodec-*.dll, avformat-*.dll, avutil-*.dll,
/// swscale-*.dll, swresample-*.dll 등, FFmpeg 7.x)는 번들된 ffmpeg\bin 폴더에서
/// 로드한다(FfmpegHelper.RegisterBinaries).
/// </summary>
internal static class Mp4Transcoder
{
    private static readonly object InitLock = new();
    private static bool _initialized;

    /// <summary>번들된 FFmpeg 네이티브 라이브러리 경로를 설정한다(최초 1회).</summary>
    public static void Initialize()
    {
        lock (InitLock)
        {
            if (_initialized)
            {
                return;
            }

            FfmpegHelper.RegisterBinaries();
            ffmpeg.av_log_set_level(ffmpeg.AV_LOG_ERROR);
            _initialized = true;
        }
    }

    public static unsafe void Convert(string inputPath, string outputPath)
    {
        AVFormatContext* ifmt = null;
        AVFormatContext* ofmt = null;
        AVCodecContext* vDec = null, aDec = null, vEnc = null, aEnc = null;
        SwsContext* sws = null;
        SwrContext* swr = null;
        AVAudioFifo* fifo = null;
        AVFrame* frame = null, vOut = null;
        AVPacket* pkt = null, encPkt = null;
        AVStream* vOutStream = null, aOutStream = null;
        int vInIdx = -1, aInIdx = -1;
        AVRational vInTb = default;
        long audioPts = 0;

        try
        {
            CheckRet(ffmpeg.avformat_open_input(&ifmt, inputPath, null, null), "입력 파일 열기");
            CheckRet(ffmpeg.avformat_find_stream_info(ifmt, null), "스트림 정보 분석");

            for (int i = 0; i < (int)ifmt->nb_streams; i++)
            {
                AVMediaType type = ifmt->streams[i]->codecpar->codec_type;
                if (type == AVMediaType.AVMEDIA_TYPE_VIDEO && vInIdx < 0)
                {
                    vInIdx = i;
                }
                else if (type == AVMediaType.AVMEDIA_TYPE_AUDIO && aInIdx < 0)
                {
                    aInIdx = i;
                }
            }

            if (vInIdx < 0 && aInIdx < 0)
            {
                throw new InvalidOperationException("입력에 오디오/비디오 스트림이 없습니다.");
            }

            CheckRet(ffmpeg.avformat_alloc_output_context2(&ofmt, null, "mp4", outputPath), "출력 컨텍스트 생성");
            bool globalHeader = (ofmt->oformat->flags & ffmpeg.AVFMT_GLOBALHEADER) != 0;

            // ---------- 비디오 ----------
            if (vInIdx >= 0)
            {
                AVStream* ist = ifmt->streams[vInIdx];
                vInTb = ist->time_base;

                AVCodec* dec = ffmpeg.avcodec_find_decoder(ist->codecpar->codec_id);
                if (dec == null)
                {
                    throw new InvalidOperationException("비디오 디코더를 찾을 수 없습니다.");
                }

                vDec = ffmpeg.avcodec_alloc_context3(dec);
                CheckRet(ffmpeg.avcodec_parameters_to_context(vDec, ist->codecpar), "비디오 디코더 설정");
                CheckRet(ffmpeg.avcodec_open2(vDec, dec, null), "비디오 디코더 열기");

                AVCodec* enc = ffmpeg.avcodec_find_encoder_by_name("libx264");
                if (enc == null)
                {
                    enc = ffmpeg.avcodec_find_encoder(AVCodecID.AV_CODEC_ID_H264);
                }

                if (enc == null)
                {
                    throw new InvalidOperationException(
                        "H.264 인코더를 찾을 수 없습니다. 네이티브 FFmpeg 빌드에 libx264가 포함되어야 합니다.");
                }

                vEnc = ffmpeg.avcodec_alloc_context3(enc);
                vEnc->width = vDec->width;
                vEnc->height = vDec->height;
                vEnc->pix_fmt = AVPixelFormat.AV_PIX_FMT_YUV420P;
                vEnc->time_base = vInTb.num > 0 ? vInTb : new AVRational { num = 1, den = 1000 };
                vEnc->framerate = ffmpeg.av_guess_frame_rate(ifmt, ist, null);
                vEnc->sample_aspect_ratio = vDec->sample_aspect_ratio;
                vEnc->gop_size = 60;
                if (globalHeader)
                {
                    vEnc->flags |= ffmpeg.AV_CODEC_FLAG_GLOBAL_HEADER;
                }

                ffmpeg.av_opt_set(vEnc->priv_data, "preset", "veryfast", 0);
                ffmpeg.av_opt_set(vEnc->priv_data, "crf", "23", 0);
                CheckRet(ffmpeg.avcodec_open2(vEnc, enc, null), "비디오 인코더 열기");

                vOutStream = ffmpeg.avformat_new_stream(ofmt, null);
                CheckRet(ffmpeg.avcodec_parameters_from_context(vOutStream->codecpar, vEnc), "비디오 스트림 설정");
                vOutStream->time_base = vEnc->time_base;

                sws = ffmpeg.sws_getContext(
                    vDec->width, vDec->height, vDec->pix_fmt,
                    vEnc->width, vEnc->height, vEnc->pix_fmt,
                    ffmpeg.SWS_BILINEAR, null, null, null);
                if (sws == null)
                {
                    throw new InvalidOperationException("비디오 변환 컨텍스트(sws) 생성 실패.");
                }
            }

            // ---------- 오디오 ----------
            if (aInIdx >= 0)
            {
                AVStream* ist = ifmt->streams[aInIdx];
                AVCodec* dec = ffmpeg.avcodec_find_decoder(ist->codecpar->codec_id);
                if (dec == null)
                {
                    throw new InvalidOperationException("오디오 디코더를 찾을 수 없습니다.");
                }

                aDec = ffmpeg.avcodec_alloc_context3(dec);
                CheckRet(ffmpeg.avcodec_parameters_to_context(aDec, ist->codecpar), "오디오 디코더 설정");
                CheckRet(ffmpeg.avcodec_open2(aDec, dec, null), "오디오 디코더 열기");

                AVCodec* enc = ffmpeg.avcodec_find_encoder(AVCodecID.AV_CODEC_ID_AAC);
                if (enc == null)
                {
                    throw new InvalidOperationException("AAC 인코더를 찾을 수 없습니다.");
                }

                aEnc = ffmpeg.avcodec_alloc_context3(enc);
                if (aDec->ch_layout.nb_channels > 0)
                {
                    AVChannelLayout srcLayout = aDec->ch_layout;
                    ffmpeg.av_channel_layout_copy(&aEnc->ch_layout, &srcLayout);
                }
                else
                {
                    ffmpeg.av_channel_layout_default(&aEnc->ch_layout, 2);
                }

                aEnc->sample_rate = aDec->sample_rate > 0 ? aDec->sample_rate : 48000;
                aEnc->sample_fmt = AVSampleFormat.AV_SAMPLE_FMT_FLTP;
                aEnc->bit_rate = 192000;
                aEnc->time_base = new AVRational { num = 1, den = aEnc->sample_rate };
                if (globalHeader)
                {
                    aEnc->flags |= ffmpeg.AV_CODEC_FLAG_GLOBAL_HEADER;
                }

                CheckRet(ffmpeg.avcodec_open2(aEnc, enc, null), "오디오 인코더 열기");

                aOutStream = ffmpeg.avformat_new_stream(ofmt, null);
                CheckRet(ffmpeg.avcodec_parameters_from_context(aOutStream->codecpar, aEnc), "오디오 스트림 설정");
                aOutStream->time_base = aEnc->time_base;

                SwrContext* swrLocal = null;
                CheckRet(ffmpeg.swr_alloc_set_opts2(
                    &swrLocal,
                    &aEnc->ch_layout, aEnc->sample_fmt, aEnc->sample_rate,
                    &aDec->ch_layout, aDec->sample_fmt, aDec->sample_rate,
                    0, null), "리샘플러 설정");
                swr = swrLocal;
                CheckRet(ffmpeg.swr_init(swr), "리샘플러 초기화");

                fifo = ffmpeg.av_audio_fifo_alloc(aEnc->sample_fmt, aEnc->ch_layout.nb_channels, 1);
                if (fifo == null)
                {
                    throw new InvalidOperationException("오디오 FIFO 생성 실패.");
                }
            }

            // ---------- 출력 파일 열기 + 헤더 ----------
            if ((ofmt->oformat->flags & ffmpeg.AVFMT_NOFILE) == 0)
            {
                CheckRet(ffmpeg.avio_open(&ofmt->pb, outputPath, ffmpeg.AVIO_FLAG_WRITE), "출력 파일 열기");
            }

            CheckRet(ffmpeg.avformat_write_header(ofmt, null), "헤더 쓰기");

            frame = ffmpeg.av_frame_alloc();
            pkt = ffmpeg.av_packet_alloc();
            encPkt = ffmpeg.av_packet_alloc();

            if (vEnc != null)
            {
                vOut = ffmpeg.av_frame_alloc();
                vOut->format = (int)vEnc->pix_fmt;
                vOut->width = vEnc->width;
                vOut->height = vEnc->height;
                CheckRet(ffmpeg.av_frame_get_buffer(vOut, 0), "비디오 출력 프레임 버퍼");
            }

            // ---------- 메인 루프 ----------
            while (ffmpeg.av_read_frame(ifmt, pkt) >= 0)
            {
                if (pkt->stream_index == vInIdx && vEnc != null)
                {
                    ProcessVideo(ofmt, vDec, vEnc, vOutStream, sws, pkt, frame, vOut, encPkt, vInTb);
                }
                else if (pkt->stream_index == aInIdx && aEnc != null)
                {
                    ProcessAudio(ofmt, aDec, aEnc, aOutStream, swr, fifo, pkt, frame, encPkt, ref audioPts);
                }

                ffmpeg.av_packet_unref(pkt);
            }

            // ---------- 플러시 ----------
            if (vEnc != null)
            {
                ProcessVideo(ofmt, vDec, vEnc, vOutStream, sws, null, frame, vOut, encPkt, vInTb);
                EncodeAndWrite(ofmt, vEnc, vOutStream, null, encPkt);
            }

            if (aEnc != null)
            {
                ProcessAudio(ofmt, aDec, aEnc, aOutStream, swr, fifo, null, frame, encPkt, ref audioPts);
                DrainFifo(ofmt, aEnc, aOutStream, fifo, encPkt, ref audioPts, flush: true);
                EncodeAndWrite(ofmt, aEnc, aOutStream, null, encPkt);
            }

            CheckRet(ffmpeg.av_write_trailer(ofmt), "트레일러 쓰기");
        }
        finally
        {
            if (frame != null) ffmpeg.av_frame_free(&frame);
            if (vOut != null) ffmpeg.av_frame_free(&vOut);
            if (pkt != null) ffmpeg.av_packet_free(&pkt);
            if (encPkt != null) ffmpeg.av_packet_free(&encPkt);
            if (sws != null) ffmpeg.sws_freeContext(sws);
            if (swr != null) ffmpeg.swr_free(&swr);
            if (fifo != null) ffmpeg.av_audio_fifo_free(fifo);
            if (vDec != null) ffmpeg.avcodec_free_context(&vDec);
            if (aDec != null) ffmpeg.avcodec_free_context(&aDec);
            if (vEnc != null) ffmpeg.avcodec_free_context(&vEnc);
            if (aEnc != null) ffmpeg.avcodec_free_context(&aEnc);
            if (ofmt != null)
            {
                if (ofmt->pb != null && (ofmt->oformat->flags & ffmpeg.AVFMT_NOFILE) == 0)
                {
                    ffmpeg.avio_closep(&ofmt->pb);
                }

                ffmpeg.avformat_free_context(ofmt);
            }

            if (ifmt != null) ffmpeg.avformat_close_input(&ifmt);
        }
    }

    private static unsafe void ProcessVideo(
        AVFormatContext* ofmt, AVCodecContext* dec, AVCodecContext* enc, AVStream* outStream,
        SwsContext* sws, AVPacket* inPkt, AVFrame* frame, AVFrame* vOut, AVPacket* encPkt, AVRational inTb)
    {
        int ret = ffmpeg.avcodec_send_packet(dec, inPkt);
        if (ret < 0 && ret != ffmpeg.AVERROR_EOF)
        {
            throw Fail("비디오 디코드", ret);
        }

        while (true)
        {
            ret = ffmpeg.avcodec_receive_frame(dec, frame);
            if (ret == ffmpeg.AVERROR(ffmpeg.EAGAIN) || ret == ffmpeg.AVERROR_EOF)
            {
                break;
            }

            if (ret < 0)
            {
                throw Fail("비디오 프레임 수신", ret);
            }

            ffmpeg.sws_scale(sws, frame->data, frame->linesize, 0, dec->height, vOut->data, vOut->linesize);

            long bts = frame->best_effort_timestamp;
            vOut->pts = bts == ffmpeg.AV_NOPTS_VALUE
                ? ffmpeg.AV_NOPTS_VALUE
                : ffmpeg.av_rescale_q(bts, inTb, enc->time_base);

            EncodeAndWrite(ofmt, enc, outStream, vOut, encPkt);
            ffmpeg.av_frame_unref(frame);
        }
    }

    private static unsafe void ProcessAudio(
        AVFormatContext* ofmt, AVCodecContext* dec, AVCodecContext* enc, AVStream* outStream,
        SwrContext* swr, AVAudioFifo* fifo, AVPacket* inPkt, AVFrame* frame, AVPacket* encPkt, ref long audioPts)
    {
        int ret = ffmpeg.avcodec_send_packet(dec, inPkt);
        if (ret < 0 && ret != ffmpeg.AVERROR_EOF)
        {
            throw Fail("오디오 디코드", ret);
        }

        int channels = enc->ch_layout.nb_channels;

        // 채널별 포인터 배열은 루프 밖에서 한 번만 스택에 잡고 매 프레임 재사용한다.
        byte** converted = stackalloc byte*[channels];

        while (true)
        {
            ret = ffmpeg.avcodec_receive_frame(dec, frame);
            if (ret == ffmpeg.AVERROR(ffmpeg.EAGAIN) || ret == ffmpeg.AVERROR_EOF)
            {
                break;
            }

            if (ret < 0)
            {
                throw Fail("오디오 프레임 수신", ret);
            }

            long delay = ffmpeg.swr_get_delay(swr, dec->sample_rate);
            int outSamples = (int)ffmpeg.av_rescale_rnd(
                delay + frame->nb_samples, enc->sample_rate, dec->sample_rate, AVRounding.AV_ROUND_UP);

            for (int c = 0; c < channels; c++)
            {
                converted[c] = null;
            }

            int linesize;
            CheckRet(ffmpeg.av_samples_alloc(converted, &linesize, channels, outSamples, enc->sample_fmt, 0),
                "오디오 변환 버퍼 할당");

            int got = ffmpeg.swr_convert(swr, converted, outSamples, frame->extended_data, frame->nb_samples);
            if (got > 0)
            {
                ffmpeg.av_audio_fifo_write(fifo, (void**)converted, got);
            }

            ffmpeg.av_freep(&converted[0]);
            ffmpeg.av_frame_unref(frame);

            DrainFifo(ofmt, enc, outStream, fifo, encPkt, ref audioPts, flush: false);
        }
    }

    private static unsafe void DrainFifo(
        AVFormatContext* ofmt, AVCodecContext* enc, AVStream* outStream,
        AVAudioFifo* fifo, AVPacket* encPkt, ref long audioPts, bool flush)
    {
        int frameSize = enc->frame_size > 0 ? enc->frame_size : 1024;

        while (ffmpeg.av_audio_fifo_size(fifo) >= frameSize
            || (flush && ffmpeg.av_audio_fifo_size(fifo) > 0))
        {
            int n = Math.Min(frameSize, ffmpeg.av_audio_fifo_size(fifo));

            AVFrame* af = ffmpeg.av_frame_alloc();
            af->nb_samples = n;
            af->format = (int)enc->sample_fmt;
            af->sample_rate = enc->sample_rate;
            AVChannelLayout encLayout = enc->ch_layout;
            ffmpeg.av_channel_layout_copy(&af->ch_layout, &encLayout);
            CheckRet(ffmpeg.av_frame_get_buffer(af, 0), "오디오 출력 프레임 버퍼");

            ffmpeg.av_audio_fifo_read(fifo, (void**)af->extended_data, n);
            af->pts = audioPts;
            audioPts += n;

            EncodeAndWrite(ofmt, enc, outStream, af, encPkt);
            ffmpeg.av_frame_free(&af);
        }
    }

    private static unsafe void EncodeAndWrite(
        AVFormatContext* ofmt, AVCodecContext* enc, AVStream* outStream, AVFrame* frame, AVPacket* pkt)
    {
        int ret = ffmpeg.avcodec_send_frame(enc, frame);
        if (ret < 0 && ret != ffmpeg.AVERROR_EOF)
        {
            throw Fail("인코딩", ret);
        }

        while (true)
        {
            ret = ffmpeg.avcodec_receive_packet(enc, pkt);
            if (ret == ffmpeg.AVERROR(ffmpeg.EAGAIN) || ret == ffmpeg.AVERROR_EOF)
            {
                break;
            }

            if (ret < 0)
            {
                throw Fail("패킷 수신", ret);
            }

            pkt->stream_index = outStream->index;
            ffmpeg.av_packet_rescale_ts(pkt, enc->time_base, outStream->time_base);
            ffmpeg.av_interleaved_write_frame(ofmt, pkt);
            ffmpeg.av_packet_unref(pkt);
        }
    }

    private static int CheckRet(int ret, string op)
    {
        if (ret < 0)
        {
            throw Fail(op, ret);
        }

        return ret;
    }

    private static unsafe InvalidOperationException Fail(string op, int ret)
    {
        byte* buffer = stackalloc byte[1024];
        ffmpeg.av_strerror(ret, buffer, 1024);
        string message = System.Runtime.InteropServices.Marshal.PtrToStringAnsi((IntPtr)buffer) ?? "";
        return new InvalidOperationException($"{op} 실패 (ffmpeg {ret}: {message})");
    }
}
