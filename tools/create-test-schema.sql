-- APSFlow DB 통합 테스트 전용 계정(스키마) 만들기
-- 서비스 데이터(apsflow 계정)와 분리해, 테스트가 apsflow.com의 데이터를 덮어쓰지 않게 한다.
--
-- 실행 : Oracle 관리자 계정으로 FREEPDB1에 접속해 이 파일을 실행한다 (비밀번호는 실행 중에 입력, 파일에 남지 않음)
--   sqlplus system@localhost:1521/FREEPDB1 @tools/create-test-schema.sql
--
-- 그다음 테스트용 연결 문자열을 사용자 환경 변수로 저장한다 :
--   [Environment]::SetEnvironmentVariable('APSFLOW_TEST_ORACLE', 'User Id=apsflow_test;Password=<입력한 비밀번호>;Data Source=localhost:1521/FREEPDB1', 'User')
-- 테이블은 테스트가 처음 실행될 때 자동으로 만들어진다.

ACCEPT test_password CHAR PROMPT 'Password for APSFLOW_TEST : ' HIDE

CREATE USER apsflow_test IDENTIFIED BY "&test_password"
    DEFAULT TABLESPACE users
    QUOTA UNLIMITED ON users;

GRANT DB_DEVELOPER_ROLE TO apsflow_test;

EXIT
