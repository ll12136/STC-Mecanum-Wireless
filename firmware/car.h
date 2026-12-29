#ifndef CAR_H
#define CAR_H
/* Portable C90 control core. Commands are never sent to motor hardware here. */
typedef unsigned char u8;
#define CAR_MAX_DUTY 70
#define CAR_PWM_STEPS 20
#define CAR_LEASE_TICKS 60  /* 60 x ~5 ms without a fresh valid frame */
#define CAR_GUARD_TICKS 17  /* at least 16 full periods with both inputs low */
extern u8 car_armed, car_mask, car_duty, car_high;
void car_init(void);
void car_stop(void);
void car_rx(u8 octet);
void car_tick(void);
u8 car_crc(u8 value, u8 octet);
#endif
