/* Host-only harness; drive the real firmware's interrupts with fake registers. */
#include <stdio.h>
#include <stdlib.h>
#define CAR_HOST_TEST 1
#include "../firmware/main.c"
static unsigned long checks;
#define CHECK(x) do { ++checks; if (!(x)) { printf("FAIL line %d: %s\n",__LINE__,#x); exit(1); } } while(0)

static void inject(u8 v)
{
    SBUF = v; RI = 1; uart_isr(); foreground();
}
static void send_frame(u8 n, u8 cmd, u8 duty, u8 corrupt)
{
    u8 crc = car_crc(car_crc(car_crc(car_crc(0,0xA5),n),cmd),duty);
    inject(0xA5); inject(n); inject(cmd); inject(duty); inject((u8)(crc ^ corrupt));
}
static void send(u8 n, u8 cmd, u8 duty) { send_frame(n,cmd,duty,0); }
static void cycles(int n)
{
    int k;
    for (k=0;k<20*n;k++) {
        timer0_isr(); foreground();
        CHECK(!((P1 & (P1 >> 1)) & 0x55));
        CHECK(car_armed || !P1);
    }
}
static void idle(void) { CHECK(!car_mask && !car_high && !car_duty && !P1); }
static void locked(void) { idle(); CHECK(!car_armed); }
static void start(void) { EA=0; reset_controller(); EA=1; locked(); }

int main(void)
{
    static const u8 cmd[] = "WSADQE";
    static const u8 pattern[] = {0x55,0xAA,0x66,0x99,0x96,0x69};
    static const u8 vector[] = "123456789";
    int i,j,k,on;
    u8 crc=0;
    for(i=0;i<9;i++) crc=car_crc(crc,vector[i]);
    CHECK(crc==0xF4);
    start(); send(1,'W',35); cycles(2); locked();
    send(2,'M',0); idle(); CHECK(car_armed);
    send(3,'W',35); cycles(1); CHECK(car_duty==2);
    cycles(1); CHECK(car_duty==4);
    send(4,'N',0); idle(); CHECK(car_armed);
    send(5,'X',0); locked(); send(6,'D',35); cycles(3); locked();
    puts("PASS startup, arm interlock, neutral, emergency stop, CRC-8/ATM");
    for(i=0;i<6;i++) for(j=10;j<=70;j+=5) {
        start(); send(254,'M',0); send(255,cmd[i],(u8)j); cycles(22);
        send(0,cmd[i],(u8)j); cycles(20);
        CHECK(car_mask==pattern[i] && car_duty==j);
        on=0;
        for(k=0;k<20;k++) {
            timer0_isr(); foreground();
            CHECK(P1==0 || P1==pattern[i]);
            if(P1) ++on;
        }
        CHECK(on==j/5);
        send(1,'N',0); idle(); CHECK(car_armed);
    }
    puts("PASS 6 directions x 13 duty levels, 4 wheel polarity, PWM, sequence wrap");
    for(i=0;i<6;i++) for(j=0;j<6;j++) if(i!=j) {
        start(); send(1,'M',0); send(2,cmd[i],35); cycles(20);
        send(3,cmd[j],35); idle(); cycles(16); idle();
        cycles(3); CHECK(car_mask==pattern[j]);
    }
    start(); send(1,'M',0); send(2,'W',35); cycles(5);
    send(3,'X',0); send(4,'M',0); send(5,'S',35); cycles(16); idle();
    cycles(3); CHECK(car_mask==0xAA);
    puts("PASS 30 direction changes and fast stop/rearm preserve brake guard");
    start(); send(20,'M',0); send(21,'W',35); cycles(30);
    send(21,'W',35); send(20,'D',35); send_frame(22,'W',35,1); cycles(29);
    CHECK(car_mask==0x55 && car_armed); cycles(1); locked();
    send(23,'W',35); cycles(5); locked();
    send(100,'X',0); send(101,'M',0); send(102,'A',35);
    /* Five quiet ticks elapsed while locked. Still stopped at 16 total;
       then allow the guard to expire and ramp through PWM quantization. */
    cycles(11); idle(); CHECK(car_armed);
    cycles(3);
    CHECK(car_mask==0x66); send(103,'W',71); locked();
    send(104,'M',0); send(105,'T',35); locked();
    puts("PASS 60-tick timeout, no automatic resume, invalid duty/command, stale frames");
    start(); inject(0xA5); inject(23); cycles(6); send(24,'M',0);
    inject(0xA5); inject(25); inject('D'); send(26,'E',35); cycles(10);
    CHECK(car_mask==0x69);
    for(i=0;i<16;i++){SBUF=0; RI=1; uart_isr();}
    CHECK(fault && !P1); foreground(); locked();
    send(27,'M',0); send(28,'S',20); cycles(25); CHECK(car_mask==0xAA);
    for(i=0;i<60;i++)timer0_isr();
    CHECK(fault && !P1); foreground(); locked();
    puts("PASS frame resync, receive overflow, foreground stall");
    printf("PASS %lu assertions; simulated hardware only\n",checks);
    return 0;
}
