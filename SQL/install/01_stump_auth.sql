CREATE DATABASE IF NOT EXISTS `stump_auth` CHARACTER SET utf8mb4;
USE `stump_auth`;

/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!50503 SET NAMES utf8mb4 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;
DROP TABLE IF EXISTS `accounts`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `accounts` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `Login` mediumtext NOT NULL,
  `PasswordHash` mediumtext NOT NULL,
  `Nickname` mediumtext NOT NULL,
  `Role` int DEFAULT '1',
  `CharactersCount` int DEFAULT '0',
  `Ticket` mediumtext,
  `SecretQuestion` mediumtext NOT NULL,
  `SecretAnswer` mediumtext NOT NULL,
  `last_ip_web` mediumtext,
  `Lang` mediumtext NOT NULL,
  `Email` mediumtext,
  `CreationDate` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  `Tokens` int DEFAULT NULL,
  `NewTokens` int NOT NULL DEFAULT '0',
  `Time` varchar(25) NOT NULL DEFAULT '0',
  `LastConnection` datetime DEFAULT NULL,
  `LastConnectedIp` mediumtext,
  `LastClientKey` mediumtext,
  `LastConnectionWorld` int DEFAULT NULL,
  `SubscriptionEnd` datetime(4) DEFAULT NULL ON UPDATE CURRENT_TIMESTAMP(4),
  `IsJailed` tinyint NOT NULL,
  `IsBanned` tinyint NOT NULL,
  `BanReason` mediumtext,
  `BanEndDate` datetime DEFAULT NULL,
  `BannerAccountId` int DEFAULT NULL,
  `LastVote` varchar(255) DEFAULT NULL,
  `LastHardwareId` text,
  `Votes` varchar(255) DEFAULT NULL,
  `Votetest` varchar(255) DEFAULT NULL,
  `VipRank` int NOT NULL DEFAULT '0',
  `vip2` int DEFAULT NULL,
  PRIMARY KEY (`Id`) USING BTREE
) ENGINE=MyISAM AUTO_INCREMENT=2 DEFAULT CHARSET=utf8mb3 ROW_FORMAT=DYNAMIC;
/*!40101 SET character_set_client = @saved_cs_client */;

/*!40000 ALTER TABLE `accounts` DISABLE KEYS */;
INSERT INTO `accounts` VALUES (1,'test','098f6bcd4621d373cade4e832627b4f6','test',5,0,NULL,'dummy?','dummy!',NULL,'fr','','2026-12-13 03:58:17',0,0,'0',NULL,NULL,NULL,NULL,'2099-01-01 00:00:00.0000',0,0,NULL,NULL,NULL,NULL,NULL,NULL,NULL,0,NULL);
/*!40000 ALTER TABLE `accounts` ENABLE KEYS */;
DROP TABLE IF EXISTS `ci_sessions`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `ci_sessions` (
  `session_id` varchar(40) NOT NULL DEFAULT '0',
  `ip_address` varchar(64) NOT NULL DEFAULT '0',
  `user_agent` varchar(120) DEFAULT NULL,
  `last_activity` int unsigned NOT NULL DEFAULT '0',
  `user_data` text NOT NULL,
  PRIMARY KEY (`session_id`) USING BTREE,
  KEY `last_activity_idx` (`last_activity`) USING BTREE
) ENGINE=MyISAM DEFAULT CHARSET=latin1 ROW_FORMAT=DYNAMIC;
/*!40101 SET character_set_client = @saved_cs_client */;

/*!40000 ALTER TABLE `ci_sessions` DISABLE KEYS */;
/*!40000 ALTER TABLE `ci_sessions` ENABLE KEYS */;
DROP TABLE IF EXISTS `clientbans`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `clientbans` (
  `Id` bigint NOT NULL AUTO_INCREMENT,
  `Date` datetime NOT NULL,
  `Duration` int DEFAULT NULL,
  `BanReason` mediumtext NOT NULL,
  `BannedBy` int DEFAULT NULL,
  `ClientKey` mediumtext NOT NULL,
  PRIMARY KEY (`Id`) USING BTREE
) ENGINE=MyISAM AUTO_INCREMENT=113 DEFAULT CHARSET=utf8mb3 ROW_FORMAT=DYNAMIC;
/*!40101 SET character_set_client = @saved_cs_client */;

/*!40000 ALTER TABLE `clientbans` DISABLE KEYS */;
/*!40000 ALTER TABLE `clientbans` ENABLE KEYS */;
DROP TABLE IF EXISTS `groups`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `groups` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `Name` mediumtext NOT NULL,
  `Role` int NOT NULL,
  `IsGameMaster` tinyint NOT NULL,
  `AvailableServersCSV` mediumtext,
  `AvailableCommandsCSV` mediumtext,
  PRIMARY KEY (`Id`) USING BTREE
) ENGINE=MyISAM AUTO_INCREMENT=9 DEFAULT CHARSET=utf8mb3 ROW_FORMAT=DYNAMIC;
/*!40101 SET character_set_client = @saved_cs_client */;

/*!40000 ALTER TABLE `groups` DISABLE KEYS */;
INSERT INTO `groups` VALUES (1,'Player',1,0,'1',NULL),(2,'Moderator',2,0,'1',NULL),(3,'GameMaster_Padawan',3,0,'1',NULL),(4,'GameMaster',4,1,'1',NULL),(5,'Administrator',5,1,'1',NULL),(6,'Administrator',6,1,'',NULL),(7,'Non_ADM',7,1,'',NULL),(8,'Developper',8,1,'',NULL);
/*!40000 ALTER TABLE `groups` ENABLE KEYS */;
DROP TABLE IF EXISTS `hardwareid_bans`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `hardwareid_bans` (
  `Id` bigint NOT NULL AUTO_INCREMENT,
  `Date` datetime NOT NULL,
  `BanReason` mediumtext NOT NULL,
  `BannedBy` int DEFAULT NULL,
  `HardwareId` mediumtext NOT NULL,
  PRIMARY KEY (`Id`) USING BTREE
) ENGINE=MyISAM AUTO_INCREMENT=3 DEFAULT CHARSET=utf8mb3 ROW_FORMAT=DYNAMIC;
/*!40101 SET character_set_client = @saved_cs_client */;

/*!40000 ALTER TABLE `hardwareid_bans` DISABLE KEYS */;
/*!40000 ALTER TABLE `hardwareid_bans` ENABLE KEYS */;
DROP TABLE IF EXISTS `ipbans`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `ipbans` (
  `Id` bigint NOT NULL AUTO_INCREMENT,
  `IPAsString` mediumtext NOT NULL,
  `Date` datetime NOT NULL,
  `Duration` int DEFAULT NULL,
  `BanReason` mediumtext NOT NULL,
  `BannedBy` int DEFAULT NULL,
  PRIMARY KEY (`Id`) USING BTREE
) ENGINE=MyISAM AUTO_INCREMENT=3 DEFAULT CHARSET=utf8mb3 ROW_FORMAT=DYNAMIC;
/*!40101 SET character_set_client = @saved_cs_client */;

/*!40000 ALTER TABLE `ipbans` DISABLE KEYS */;
/*!40000 ALTER TABLE `ipbans` ENABLE KEYS */;
DROP TABLE IF EXISTS `worlds`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `worlds` (
  `Id` int NOT NULL,
  `Name` mediumtext NOT NULL,
  `Port` int NOT NULL,
  `Address` mediumtext NOT NULL,
  `RequireSubscription` tinyint NOT NULL,
  `Completion` int NOT NULL,
  `ServerSelectable` tinyint NOT NULL,
  `CharCapacity` int NOT NULL,
  `CharsCount` int DEFAULT NULL,
  `RequiredRole` int NOT NULL,
  `Status` int NOT NULL,
  PRIMARY KEY (`Id`) USING BTREE
) ENGINE=MyISAM DEFAULT CHARSET=utf8mb3 ROW_FORMAT=DYNAMIC;
/*!40101 SET character_set_client = @saved_cs_client */;

/*!40000 ALTER TABLE `worlds` DISABLE KEYS */;
INSERT INTO `worlds` VALUES (1,'Solofus',3467,'127.0.0.1',0,0,1,2000,0,1,3);
/*!40000 ALTER TABLE `worlds` ENABLE KEYS */;
DROP TABLE IF EXISTS `worlds_characters`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `worlds_characters` (
  `Id` bigint NOT NULL AUTO_INCREMENT,
  `CharacterId` int NOT NULL,
  `AccountId` int NOT NULL,
  `WorldId` int NOT NULL,
  `created_at` timestamp NULL DEFAULT NULL,
  `updated_at` timestamp NULL DEFAULT NULL,
  PRIMARY KEY (`Id`) USING BTREE
) ENGINE=MyISAM AUTO_INCREMENT=856 DEFAULT CHARSET=utf8mb3 ROW_FORMAT=FIXED;
/*!40101 SET character_set_client = @saved_cs_client */;

/*!40000 ALTER TABLE `worlds_characters` DISABLE KEYS */;
/*!40000 ALTER TABLE `worlds_characters` ENABLE KEYS */;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;

