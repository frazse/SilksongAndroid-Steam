#include <QApplication>
#include <QBuffer>
#include <QCommandLineParser>
#include <QElapsedTimer>
#include <QHostAddress>
#include <QImageReader>
#include <QMouseEvent>
#include <QPainter>
#include <QTimer>
#include <QUdpSocket>
#include <QWidget>
#include <QVector>
#include <algorithm>
#include <cstdio>
#include "bottom_claim.h"

struct Frame {
    QImage image;
    int sequence=0, touches=0;
    QByteArray state="probe";
};
static Frame decode(const QByteArray &packet, const QByteArray &token) {
    if (packet.size()>513000 || token.isEmpty()) return {};
    int newline=packet.indexOf('\n');
    if (newline<0 || newline>160) return {};
    auto fields=packet.left(newline).split(' ');
    if ((fields.size()!=4 && fields.size()!=5) || fields[0]!="SDS1" || fields[1]!=token) return {};
    QByteArray state=fields.size()==5?fields[4]:QByteArray("probe");
    if (state!="probe" && state!="map" && state!="menu" && state!="nomap" && state!="waiting" && state!="error" && state!="shell") return {};
    bool seqOk=false, touchOk=false;
    int seq=fields[2].toInt(&seqOk), touches=fields[3].toInt(&touchOk);
    if (!seqOk || !touchOk || seq<1 || touches<0) return {};
    QByteArray bytes=packet.mid(newline+1);
    QBuffer buffer(&bytes); buffer.open(QIODevice::ReadOnly);
    QImageReader reader(&buffer,"JPEG");
    auto size=reader.size();
    if (!size.isValid() || size.width()>1280 || size.height()>1280) return {};
    return {reader.read(),seq,touches,state};
}
// At most one bounded in-flight frame. Late or incomplete frames are discarded.
class Fragments {
public:
    QByteArray take(const QByteArray &packet, const QByteArray &token, quint16 senderPort) {
        if (!packet.startsWith("SDS2 ")) return packet;
        int newline=packet.indexOf('\n');
        if (newline<0 || newline>160) return {};
        auto fields=packet.left(newline).split(' ');
        if (fields.size()!=7 || fields[1]!=token || fields[4]!="shell") return {};
        bool a=false,b=false,c=false,d=false;
        int seq=fields[2].toInt(&a), touches=fields[3].toInt(&b),
            part=fields[5].toInt(&c), count=fields[6].toInt(&d);
        QByteArray payload=packet.mid(newline+1);
        if (!a||!b||!c||!d||seq<1||touches<0||part<0||count<1||count>32||
            part>=count||payload.isEmpty()||payload.size()>16000) return {};
        if (senderPort!=port_ || !age_.isValid() || age_.elapsed()>2000 || seq>seq_) {
            seq_=seq; port_=senderPort; parts_=QVector<QByteArray>(count); received_=0; age_.restart();
        }
        if (seq!=seq_ || count!=parts_.size() || age_.elapsed()>1200) return {};
        if (parts_[part].isEmpty()) { parts_[part]=payload; ++received_; }
        if (received_!=count) return {};
        QByteArray frame="SDS1 "+token+" "+QByteArray::number(seq)+" "+QByteArray::number(touches)+" shell\n";
        for (auto &piece:parts_) frame+=piece;
        // A duplicate cannot re-complete this frame.
        received_=count+1;
        return frame;
    }
private:
    QVector<QByteArray> parts_; int seq_=0, received_=0;
    quint16 port_=0; QElapsedTimer age_;
};
class Panel : public QWidget {
public:
    Panel(quint16 port, QByteArray token): token_(token) {
        setWindowTitle("Silksong Steam");
        resize(620,540);
        if (!sock_.bind(QHostAddress::LocalHost,port,QUdpSocket::DontShareAddress))
            std::fprintf(stderr,"Could not bind probe port\n");
        sock_.setSocketOption(QAbstractSocket::ReceiveBufferSizeSocketOption, 2 * 1024 * 1024);
        connect(&sock_,&QUdpSocket::readyRead,this,[this] {
            while (sock_.hasPendingDatagrams()) {
                auto size=sock_.pendingDatagramSize();
                if (size<=0 || size>60000) { char ch; sock_.readDatagram(&ch,1); continue; }
                QByteArray packet(int(size),'\0');
                QHostAddress sender; quint16 port;
                if (sock_.readDatagram(packet.data(),packet.size(),&sender,&port)!=size || !sender.isLoopback()) continue;
                auto frame=decode(fragments_.take(packet,token_,port),token_);
                if (frame.image.isNull()) continue;
                if (!age_.isValid()) std::fprintf(stderr,"Received first Unity render frame\n");
                frame_=frame; sender_=sender; senderPort_=port; age_.restart();
            }
            update();
        });
        auto *timer=new QTimer(this);
        connect(timer,&QTimer::timeout,this,[this]{update();});
        timer->start(300);
    }
protected:
    void paintEvent(QPaintEvent *) override {
        QPainter p(this); p.fillRect(rect(),QColor("#111820"));
        const double scale=qMin(width()/620.0,height()/540.0);
        p.scale(scale,scale);
        p.translate((width()/scale-620)/2,(height()/scale-540)/2);
        auto label=[&p](QRectF r, QString text,int size,QColor c) {
            QFont f=p.font(); f.setPixelSize(size); p.setFont(f); p.setPen(c);
            p.drawText(r,Qt::AlignCenter,text);
        };
        bool live=age_.isValid() && age_.elapsed()<2000;
        if (live && frame_.state=="shell") {
            p.fillRect(QRectF(0,0,620,540),Qt::black);
            imageRect_=QRectF(0,0,620,540);
            p.drawImage(imageRect_,frame_.image);
            return;
        }
        if (live && frame_.state=="map") {
            label({12,5,596,35},"Area map",22,Qt::white);
            QSizeF size=frame_.image.size();
            size.scale(QSizeF(600,474),Qt::KeepAspectRatio);
            imageRect_=QRectF(QPointF(310-size.width()/2,40+(474-size.height())/2),size);
            p.drawImage(imageRect_,frame_.image);
            label({12,514,596,24},"Live map  ·  Preview",15,QColor("#b7c0cf"));
            return;
        }
        if (live && (frame_.state=="menu" || frame_.state=="nomap" || frame_.state=="waiting")) {
            imageRect_=QRectF();
            label({12,15,596,45},"Silksong Steam",27,Qt::white);
            QString status=frame_.state=="menu"?"Load a save to show the map":
                frame_.state=="nomap"?"No map unlocked for this area":"Waiting for the area map";
            label({12,200,596,100},status,24,QColor("#b7c0cf"));
            label({12,500,596,30},QString("Connected · frame %1").arg(frame_.sequence),16,QColor("#70dbb0"));
            return;
        }
        label({12,15,596,45},"Silksong Steam - transport probe",25,Qt::white);
        label({12,60,596,35},live?(frame_.state=="error"?"Map adapter failed; probe active":"Unity frame received"):"Waiting for Unity plugin",20,live?QColor("#70dbb0"):QColor("#d0b180"));
        imageRect_=QRectF(110,106,400,350);
        if (live) p.drawImage(imageRect_,frame_.image);
        else p.fillRect(imageRect_,QColor("#263440"));
        label({12,465,596,35},QString("Frame %1    Touches acknowledged: %2").arg(frame_.sequence).arg(frame_.touches),21,Qt::white);
        label({12,500,596,30},"Tap the colour field to test touch",17,QColor("#b7c0cf"));
    }
    void mousePressEvent(QMouseEvent *e) override {
        if (e->button()!=Qt::LeftButton || !age_.isValid() || age_.elapsed()>=2000) return;
        if (frame_.state=="shell") {
            dragging_=sendPoint(0,e->position(),false);
            return;
        }
        if (frame_.state!="probe" && frame_.state!="error") return;
        const double scale=qMin(width()/620.0,height()/540.0);
        QPointF point=e->position()/scale-QPointF((width()/scale-620)/2,(height()/scale-540)/2);
        if (!imageRect_.contains(point)) return;
        double x=(point.x()-imageRect_.x())/imageRect_.width();
        double y=(point.y()-imageRect_.y())/imageRect_.height();
        QByteArray message="TOUCH1 "+token_+" "+QByteArray::number(x,'f',5)+" "+QByteArray::number(y,'f',5);
        sock_.writeDatagram(message,sender_,senderPort_);
    }
    void mouseMoveEvent(QMouseEvent *e) override {
        if (dragging_) sendPoint(1,e->position(),true);
    }
    void mouseReleaseEvent(QMouseEvent *e) override {
        if (dragging_ && e->button()==Qt::LeftButton) { sendPoint(2,e->position(),true); dragging_=false; }
    }
    void focusOutEvent(QFocusEvent *e) override {
        if (dragging_) { sendPoint(3,QPointF(),true); dragging_=false; }
        QWidget::focusOutEvent(e);
    }
private:
    bool sendPoint(int phase,QPointF raw,bool clamp) {
        if (frame_.state!="shell" || !age_.isValid() || age_.elapsed()>=2000 || imageRect_.isEmpty()) return false;
        const double scale=qMin(width()/620.0,height()/540.0);
        QPointF point=raw/scale-QPointF((width()/scale-620)/2,(height()/scale-540)/2);
        if (!clamp && !imageRect_.contains(point)) return false;
        double x=std::clamp((point.x()-imageRect_.x())/imageRect_.width(),0.0,1.0);
        double y=std::clamp((point.y()-imageRect_.y())/imageRect_.height(),0.0,1.0);
        QByteArray msg="POINT1 "+token_+" "+QByteArray::number(phase)+" "+QByteArray::number(x,'f',5)+" "+QByteArray::number(y,'f',5);
        return sock_.writeDatagram(msg,sender_,senderPort_)>=0;
    }
    bool dragging_=false;
    Fragments fragments_;
    QUdpSocket sock_; QByteArray token_; QElapsedTimer age_; Frame frame_;
    QHostAddress sender_; quint16 senderPort_=0; QRectF imageRect_;
};
int main(int argc,char **argv) {
    QApplication app(argc,argv);
    QCommandLineParser parser; parser.addHelpOption();
    parser.addOption(QCommandLineOption("port","UDP port","port","19429"));
    parser.addOption(QCommandLineOption("fullscreen","Use fullscreen"));
    parser.addOption(QCommandLineOption("claim-bottom","Claim Armada bottom layer"));
    parser.addOption(QCommandLineOption("self-test","Test frame decoding"));
    parser.process(app);
    if (parser.isSet("self-test")) {
        QImage test(320,280,QImage::Format_RGB32); test.fill(Qt::cyan);
        QByteArray bytes; QBuffer buffer(&bytes);
        if (!buffer.open(QIODevice::WriteOnly) || !test.save(&buffer,"JPEG")) return 1;
        auto good=decode("SDS1 demo 1 2\n"+bytes,"demo");
        auto mapped=decode("SDS1 demo 2 0 map\n"+bytes,"demo");
        Fragments fs;
        auto half=bytes.size()/2;
        auto incomplete=fs.take("SDS2 demo 3 0 shell 0 2\n"+bytes.left(half),"demo",10000);
        auto assembled=decode(fs.take("SDS2 demo 3 0 shell 1 2\n"+bytes.mid(half),"demo",10000),"demo");
        return !incomplete.isEmpty() || assembled.state!="shell" || assembled.image.size()!=test.size() ||
            good.image.size()!=test.size() || good.touches!=2 || mapped.state!="map" || mapped.image.isNull() || !decode("SDS1 wrong 1 2\n"+bytes,"demo").image.isNull();
    }
    bool ok=false; int port=parser.value("port").toInt(&ok);
    auto token=qgetenv("SILKSCREEN_TOKEN");
    if (!ok || port<1024 || port>65535 || token.isEmpty()) return 2;
    Panel panel(quint16(port),token);
    if (parser.isSet("fullscreen")) panel.showFullScreen(); else panel.show();
    if (parser.isSet("claim-bottom") && QGuiApplication::platformName()=="xcb") {
        auto *timer=new QTimer(&panel);
        QObject::connect(timer,&QTimer::timeout,&panel,[&panel,claimed=false]() mutable {
            if (claimBottomWindow(panel.winId()) && !claimed) { std::fprintf(stderr,"Claimed bottom screen\n"); claimed=true; }
        });
        timer->start(1000);
    }
    return app.exec();
}
